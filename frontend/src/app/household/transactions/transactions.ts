import { Component, OnInit, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSortModule } from '@angular/material/sort';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule } from '@jsverse/transloco';
import { debounceTime } from 'rxjs';
import { ColumnReorder } from '../../components/column-reorder/column-reorder';
import { DataTableController } from '../../shared/data-table-controller';
import { LatestRequest } from '../../shared/latest-request';
import { HouseholdPage } from '../household-page';
import { LedgerOptions, LedgerTransaction, TRANSACTION_TYPES } from '../ledger';
import { toMoneyText } from '../money';
import { addMonths, periodOf } from '../period';
import { TransactionForm, TransactionSave } from '../transaction-form/transaction-form';

@Component({
  selector: 'app-ledger-transactions',
  imports: [
    ReactiveFormsModule, RouterLink, MatButtonModule, MatCardModule, MatFormFieldModule, MatIconModule, MatInputModule, MatPaginatorModule,
    MatProgressBarModule, MatSelectModule, MatSortModule, MatTableModule, MatTooltipModule, TranslocoModule, ColumnReorder,
    TransactionForm,
  ],
  templateUrl: './transactions.html',
  styleUrl: '../household.scss',
})
export class LedgerTransactionsPage extends HouseholdPage implements OnInit {
  private fb = inject(NonNullableFormBuilder);
  private route = inject(ActivatedRoute);
  private listRequest = new LatestRequest();
  private form = viewChild(TransactionForm);

  types = TRANSACTION_TYPES;
  options = signal<LedgerOptions | null>(null);
  transactions = signal<LedgerTransaction[]>([]);
  totalCount = signal(0);
  showForm = signal(false);
  editing = signal<LedgerTransaction | null>(null);
  saving = signal(false);

  // Six years back.
  periods = Array.from({ length: 74 }, (_, i) => addMonths(periodOf(new Date()), 1 - i));

  filters = this.fb.group({
    search: '',
    periodCode: this.fb.control<number | null>(null),
    // Set only when coming from a report; shown as a removable label.
    fromPeriod: this.fb.control<number | null>(null),
    toPeriod: this.fb.control<number | null>(null),
    accountId: this.fb.control<string | null>(null),
    type: this.fb.control<string | null>(null),
    categoryId: this.fb.control<string | null>(null),
    locationId: this.fb.control<string | null>(null),
    eventId: this.fb.control<string | null>(null),
    actorPersonId: this.fb.control<number | null>(null),
    status: this.fb.control<string | null>(null),
  });

  table = new DataTableController<LedgerTransaction>({
    tableKey: 'ledger-transactions',
    defaultSort: { active: 'date', direction: 'desc' },
    onChange: () => this.load(),
    columns: [
      { key: 'date', header: () => this.label('date'), sortable: true, exportValue: (t) => t.date },
      { key: 'period', header: () => this.label('period'), sortable: true, exportValue: (t) => this.formatPeriod(t.periodCode) },
      { key: 'type', header: () => this.label('type'), exportValue: (t) => this.label('types.' + t.type) },
      { key: 'account', header: () => this.label('account'), exportValue: (t) => t.entries.map((e) => e.accountName).join(' → ') },
      { key: 'category', header: () => this.label('category'), sortable: true, exportValue: (t) => t.categoryName ?? '' },
      { key: 'description', header: () => this.label('description'), sortable: true, exportValue: (t) => t.description },
      { key: 'location', header: () => this.label('location'), exportValue: (t) => [t.locationName, t.eventName].filter(Boolean).join(' / ') },
      { key: 'actor', header: () => this.label('actor'), exportValue: (t) => t.actorName ?? '' },
      {
        key: 'amount',
        header: () => this.label('amount'),
        exportValue: (t) => toMoneyText(this.shownAmount(t), this.digitsOf(t.entries[0].currencyCode)),
      },
    ],
  });

  constructor() {
    super();
    this.filters.valueChanges.pipe(debounceTime(300), takeUntilDestroyed()).subscribe(() => {
      this.table.pageIndex = 0;
      this.load();
    });
  }

  ngOnInit(): void {
    this.table.restore();
    this.readAddress();
    this.loadOptions();
    this.load();
  }

  // Expenses are shown as negative. A movement between accounts is shown as the plain amount,
  // because it depends on which of the two accounts you look from.
  shownAmount(t: LedgerTransaction): number {
    return t.type === 'Expense' ? -t.amount : t.amount;
  }

  load(): void {
    this.loading.set(true);
    const query = {
      ...this.filters.getRawValue(),
      page: this.table.page,
      pageSize: this.table.pageSize,
      sortBy: this.table.sortActive,
      sortDirection: this.table.sortDirection || 'desc',
    };
    this.listRequest.run(this.ledger.getTransactions(query), {
      next: (page) => {
        this.transactions.set(page.items);
        this.totalCount.set(page.totalCount);
        this.loading.set(false);
      },
      error: (err) => this.showError(err, 'common.loadError'),
    });
  }

  exportRows(): void {
    this.table.exportRows('transactions.csv', this.transactions());
  }

  openForm(transaction: LedgerTransaction | null): void {
    this.errorMessage.set(null);
    this.editing.set(transaction);
    this.showForm.set(true);
  }

  closeForm(): void {
    this.showForm.set(false);
    this.editing.set(null);
  }

  save({ data, addAnother }: TransactionSave): void {
    this.saving.set(true);
    this.errorMessage.set(null);
    this.ledger.saveTransaction(data, this.editing()?.id).subscribe({
      next: () => {
        this.saving.set(false);
        if (addAnother) this.form()?.prepareNext();
        else this.closeForm();
        this.load();
      },
      error: (err) => {
        this.saving.set(false);
        this.showError(err, 'common.saveError');
        // Someone else changed it: show the current data in the list.
        if (err.status === 409) this.load();
      },
    });
  }

  remove(transaction: LedgerTransaction): void {
    this.confirm('household.deleteTitle', 'household.deleteMessage', { name: transaction.description }, 'household.delete').subscribe(() =>
      this.ledger.deleteTransaction(transaction).subscribe({
        next: () => {
          if (this.editing()?.id === transaction.id) this.closeForm();
          this.errorMessage.set(null);
          this.load();
        },
        error: (err) => {
          this.showError(err, 'common.deleteError');
          if (err.status === 409) this.load();
        },
      }),
    );
  }

  clearRange(): void {
    this.filters.patchValue({ fromPeriod: null, toPeriod: null });
  }

  // A report links here with the filters in the address.
  private readAddress(): void {
    const params = { ...this.route.snapshot.queryParams };
    for (const key of ['periodCode', 'fromPeriod', 'toPeriod', 'actorPersonId']) if (params[key]) params[key] = Number(params[key]);
    this.filters.patchValue(params, { emitEvent: false });
  }

  private loadOptions(): void {
    this.ledger.getOptions().subscribe({
      next: (options) => {
        this.setCurrencies(options.currencies);
        this.options.set(options);
      },
      error: (err) => this.showError(err, 'common.loadError'),
    });
  }

  private label(key: string): string {
    return this.transloco.translate('household.' + key);
  }
}
