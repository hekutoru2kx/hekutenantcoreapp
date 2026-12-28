import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { DateAdapter, MAT_DATE_FORMATS } from '@angular/material/core';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { YMD_DATE_FORMATS, YmdDateAdapter } from '../../shared/ymd-date-adapter';
import {
  LedgerOptions, LedgerTransaction, LedgerTransactionType, SaveLedgerTransaction, TRANSACTION_TYPES, isDebt, needsCategory, needsTarget,
} from '../ledger';
import { formatMoney, parseMoney, toMoneyText } from '../money';
import { addMonths, formatPeriod, isFarFromPeriod, parseYmd, periodOf, toYmd } from '../period';

export interface TransactionSave {
  data: SaveLedgerTransaction;
  addAnother: boolean;
}

@Component({
  selector: 'app-ledger-transaction-form',
  imports: [
    ReactiveFormsModule, MatButtonModule, MatDatepickerModule, MatFormFieldModule, MatInputModule, MatSelectModule,
    MatSlideToggleModule, TranslocoModule,
  ],
  providers: [
    { provide: DateAdapter, useClass: YmdDateAdapter },
    { provide: MAT_DATE_FORMATS, useValue: YMD_DATE_FORMATS },
  ],
  templateUrl: './transaction-form.html',
  styleUrl: '../household.scss',
})
export class TransactionForm {
  private fb = inject(NonNullableFormBuilder);
  private transloco = inject(TranslocoService);

  options = input.required<LedgerOptions>();
  transaction = input<LedgerTransaction | null>(null);
  saving = input(false);

  saved = output<TransactionSave>();
  cancelled = output<void>();

  types = TRANSACTION_TYPES;
  formatPeriod = formatPeriod;
  invalidMessage = signal<string | null>(null);

  form = this.fb.group({
    type: this.fb.control<LedgerTransactionType>('Expense'),
    date: this.fb.control<Date | null>(new Date(), Validators.required),
    periodCode: periodOf(new Date()),
    accountId: ['', Validators.required],
    targetAccountId: '',
    amount: '',
    credit: '',
    description: ['', [Validators.required, Validators.maxLength(300)]],
    comments: ['', Validators.maxLength(2000)],
    actorPersonId: this.fb.control<number | null>(null),
    categoryId: this.fb.control<string | null>(null),
    locationId: this.fb.control<string | null>(null),
    eventId: this.fb.control<string | null>(null),
    pending: false,
  });

  private value = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  type = computed(() => this.value().type ?? 'Expense');
  showTarget = computed(() => needsTarget(this.type()));
  isAdjustment = computed(() => this.type() === 'Adjustment');
  categoryRequired = computed(() => needsCategory(this.type()));

  private account = computed(() => this.options().accounts.find((a) => a.id === this.value().accountId));
  private currencyCode = computed(() => this.account()?.currencyCode ?? 'COP');
  private digits = computed(() => this.options().currencies.find((c) => c.code === this.currencyCode())?.decimalDigits ?? 2);

  // What the typed amount was understood as, shown under the box.
  amountPreview = computed(() => this.preview(this.value().amount ?? ''));
  creditPreview = computed(() => this.preview(this.value().credit ?? ''));

  farFromPeriod = computed(() => {
    const { date, periodCode } = this.value();
    return !!date && !!periodCode && isFarFromPeriod(date, periodCode);
  });

  // A person's account only takes part in debts and adjustments. Inactive accounts are offered
  // only on a transaction that already uses them.
  accounts = computed(() => {
    const used = new Set(this.transaction()?.entries.map((e) => e.accountId));
    return this.options().accounts.filter(
      (a) => (a.isActive || used.has(a.id)) && (a.type !== 'Person' || isDebt(this.type()) || this.isAdjustment()),
    );
  });
  targets = computed(() =>
    this.accounts().filter((a) => a.id !== this.value().accountId && a.currencyCode === this.currencyCode()),
  );

  categories = computed(() => this.active(this.options().categories, this.transaction()?.categoryId));
  locations = computed(() => this.active(this.options().locations, this.transaction()?.locationId));
  events = computed(() => this.active(this.options().events, this.transaction()?.eventId));

  // Open months around today, plus the one already chosen.
  periods = computed(() => {
    const today = periodOf(new Date());
    const codes = new Set(Array.from({ length: 15 }, (_, i) => addMonths(today, 2 - i)));
    const current = this.transaction()?.periodCode;
    if (current) codes.add(current);
    return [...codes].filter((c) => !this.options().closedPeriods.includes(c)).sort((a, b) => b - a);
  });

  constructor() {
    effect(() => this.fill(this.transaction()));
  }

  onDateChange(date: Date | null): void {
    // The period is only suggested for a new transaction; an existing one keeps its own.
    if (!date || this.transaction() || this.form.controls.periodCode.dirty) return;
    const code = periodOf(date);
    if (this.periods().includes(code)) this.form.controls.periodCode.setValue(code);
  }

  submit(addAnother: boolean): void {
    this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const amount = this.read(v.amount);
    const credit = this.isAdjustment() ? this.read(v.credit) : 0;
    const problem =
      this.form.invalid || (this.categoryRequired() && !v.categoryId) || (this.showTarget() && !v.targetAccountId)
        ? 'household.form.missing'
        : amount === null || credit === null || (this.isAdjustment() ? !amount && !credit : amount <= 0)
          ? 'household.form.amountInvalid'
          : null;
    this.invalidMessage.set(problem);
    if (problem) return;

    this.saved.emit({
      addAnother,
      data: {
        version: this.transaction()?.version ?? 0,
        type: v.type,
        status: v.pending ? 'Pending' : 'Confirmed',
        date: toYmd(v.date)!,
        periodCode: v.periodCode,
        accountId: v.accountId,
        targetAccountId: this.showTarget() ? v.targetAccountId : null,
        amount: amount!,
        credit: credit!,
        description: v.description,
        comments: v.comments || null,
        actorPersonId: v.actorPersonId,
        categoryId: v.categoryId,
        locationId: v.locationId,
        eventId: v.eventId,
      },
    });
  }

  // After "save and add another": keeps the date, period, account and lists, like filling the
  // next row of a spreadsheet.
  prepareNext(): void {
    this.form.patchValue({ amount: '', credit: '', description: '', comments: '' });
    this.form.markAsUntouched();
  }

  private fill(t: LedgerTransaction | null): void {
    if (!t) {
      this.form.controls.actorPersonId.setValue(this.options().currentPersonId);
      return;
    }
    const digits = this.options().currencies.find((c) => c.code === t.entries[0].currencyCode)?.decimalDigits ?? 2;
    this.form.setValue({
      type: t.type,
      date: parseYmd(t.date),
      periodCode: t.periodCode,
      accountId: t.entries[0].accountId,
      targetAccountId: t.entries[1]?.accountId ?? '',
      amount: toMoneyText(t.amount, digits),
      credit: t.credit ? toMoneyText(t.credit, digits) : '',
      description: t.description,
      comments: t.comments ?? '',
      actorPersonId: t.actorPersonId,
      categoryId: t.categoryId,
      locationId: t.locationId,
      eventId: t.eventId,
      pending: t.status === 'Pending',
    });
  }

  private active<T extends { id: string; isActive: boolean }>(items: T[], currentId?: string | null): T[] {
    return items.filter((i) => i.isActive || i.id === currentId);
  }

  // An empty box counts as zero in an adjustment, where either value may be left out.
  private read(text: string): number | null {
    return !text.trim() && this.isAdjustment() ? 0 : parseMoney(text, this.digits());
  }

  private preview(text: string): string {
    const minor = parseMoney(text, this.digits());
    return minor === null ? '' : formatMoney(minor, this.currencyCode(), this.digits(), this.transloco.getActiveLang());
  }
}
