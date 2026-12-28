import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Params, Router, RouterLink } from '@angular/router';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule } from '@jsverse/transloco';
import { debounceTime } from 'rxjs';
import { LatestRequest } from '../../shared/latest-request';
import { HouseholdPage } from '../household-page';
import { LedgerDebt, LedgerOptions, LedgerReport, REPORT_GROUPS, ReportCurrency, ReportGroup, ReportGroupBy } from '../ledger';
import { addMonths, periodOf } from '../period';
import { niceScale } from './scale';

// Which filter of the transactions list shows the rows behind a group.
const GROUP_FILTER: Record<ReportGroupBy, string> = {
  Category: 'categoryId', Event: 'eventId', Location: 'locationId', Actor: 'actorPersonId', Account: 'accountId', Period: 'periodCode',
};

@Component({
  selector: 'app-ledger-reports',
  imports: [
    ReactiveFormsModule, RouterLink, MatButtonToggleModule, MatCardModule, MatFormFieldModule, MatProgressBarModule, MatSelectModule,
    MatTooltipModule, TranslocoModule,
  ],
  templateUrl: './reports.html',
  styleUrls: ['../household.scss', './reports.scss'],
})
export class LedgerReportsPage extends HouseholdPage implements OnInit {
  private fb = inject(NonNullableFormBuilder);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private request = new LatestRequest();

  groups = REPORT_GROUPS;
  thisPeriod = periodOf(new Date());
  view = signal<'spending' | 'debts'>('spending');
  options = signal<LedgerOptions | null>(null);
  report = signal<LedgerReport | null>(null);
  debts = signal<LedgerDebt[] | null>(null);

  // range: "all", "last12", "custom" or a year.
  filters = this.fb.group({
    range: String(Math.floor(this.thisPeriod / 100)),
    from: this.thisPeriod,
    to: this.thisPeriod,
    groupBy: this.fb.control<ReportGroupBy>('Category'),
    accountId: this.fb.control<string | null>(null),
    categoryId: this.fb.control<string | null>(null),
    eventId: this.fb.control<string | null>(null),
    locationId: this.fb.control<string | null>(null),
    actorPersonId: this.fb.control<number | null>(null),
  });

  // Newest first. Includes today's, so there is something to choose before the first transaction.
  periods = computed(() => {
    const last = Math.max(this.report()?.lastPeriod ?? 0, this.thisPeriod);
    const first = Math.min(this.report()?.firstPeriod ?? this.thisPeriod, this.thisPeriod);
    const codes: number[] = [];
    for (let code = last; code >= first; code = addMonths(code, -1)) codes.push(code);
    return codes;
  });
  years = computed(() => [...new Set(this.periods().map((code) => String(Math.floor(code / 100))))]);

  constructor() {
    super();
    this.filters.valueChanges.pipe(debounceTime(100), takeUntilDestroyed()).subscribe(() => {
      // In the address, so coming back from the transactions keeps what was chosen.
      const { from, to, ...rest } = this.filters.getRawValue();
      const queryParams = rest.range === 'custom' ? { ...rest, from, to } : rest;
      this.router.navigate([], { relativeTo: this.route, queryParams, replaceUrl: true });
      this.load();
    });
  }

  ngOnInit(): void {
    const saved = this.route.snapshot.queryParams;
    const numbers = Object.fromEntries(['from', 'to', 'actorPersonId'].filter((k) => Number(saved[k])).map((k) => [k, Number(saved[k])]));
    this.filters.patchValue({ ...saved, ...numbers }, { emitEvent: false });
    this.ledger.getOptions().subscribe({
      next: (options) => {
        this.setCurrencies(options.currencies);
        this.options.set(options);
      },
      error: (err) => this.showError(err, 'common.loadError'),
    });
    this.load();
  }

  show(view: 'spending' | 'debts'): void {
    this.view.set(view);
    if (view === 'debts') this.loadDebts();
  }

  // The share of the spending: "12%", or "<1%" for the smallest.
  share(expense: number, total: number): string {
    const percent = (value: number) => new Intl.NumberFormat(this.transloco.getActiveLang(), { style: 'percent' }).format(value);
    return expense / total < 0.01 ? `<${percent(0.01)}` : percent(expense / total);
  }

  widest(currency: ReportCurrency): number {
    return Math.max(1, ...currency.groups.map((g) => g.amounts.expense));
  }

  // An average in whole pesos: cents would only be noise.
  roundUnits(minor: number, currencyCode: string): number {
    const unit = 10 ** this.digitsOf(currencyCode);
    return Math.round(minor / unit) * unit;
  }

  scale(currency: ReportCurrency): { top: number; ticks: number[] } {
    return niceScale(Math.max(...currency.periods.map((p) => Math.max(p.amounts.income, p.amounts.expense))));
  }

  shortMoney(minor: number, currencyCode: string): string {
    return new Intl.NumberFormat(this.transloco.getActiveLang(), { notation: 'compact' }).format(minor / 10 ** this.digitsOf(currencyCode));
  }

  periodSummary(period: ReportCurrency['periods'][number], currencyCode: string): string {
    const line = (key: string, value: number) => `${this.transloco.translate('household.reports.' + key)}: ${this.money(value, currencyCode)}`;
    const { income, expense, other } = period.amounts;
    return [this.formatPeriod(period.code), line('income', income), line('expenses', expense), line('other', other)].join('\n');
  }

  groupName(group: ReportGroup): string {
    if (this.filters.value.groupBy === 'Period') return this.formatPeriod(Number(group.id));
    return group.name ?? this.transloco.translate('household.reports.none.' + this.filters.value.groupBy);
  }

  // The transactions behind a number. Null when the list can't show them ("no category").
  linkTo(id: string | null, type: 'Income' | 'Expense'): Params | null {
    return id === null ? null : { ...this.query(), [GROUP_FILTER[this.filters.getRawValue().groupBy]]: id, type, status: 'Confirmed' };
  }

  linkToPeriod(code: number): Params {
    return { ...this.query(), periodCode: code, status: 'Confirmed' };
  }

  private query(): Params {
    const { range, from, to, groupBy: _, ...rest } = this.filters.getRawValue();
    const limits: Record<string, [number, number]> = {
      last12: [addMonths(this.thisPeriod, -11), this.thisPeriod],
      custom: [Math.min(from, to), Math.max(from, to)],
    };
    const [fromPeriod, toPeriod] = range === 'all' ? [null, null] : (limits[range] ?? [Number(range) * 100 + 1, Number(range) * 100 + 12]);
    return { fromPeriod, toPeriod, ...rest };
  }

  private load(): void {
    this.loading.set(true);
    this.errorMessage.set(null);
    this.request.run(this.ledger.getReport({ ...this.query(), groupBy: this.filters.getRawValue().groupBy }), {
      next: (report) => {
        this.report.set(report);
        this.loading.set(false);
      },
      error: (err) => this.showError(err, 'common.loadError'),
    });
  }

  private loadDebts(): void {
    this.ledger.getDebts().subscribe({
      next: (debts) => this.debts.set(debts),
      error: (err) => this.showError(err, 'common.loadError'),
    });
  }
}
