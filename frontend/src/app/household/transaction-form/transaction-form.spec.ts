import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideTestApp } from '../../testing/test-providers';
import { LedgerAccount, LedgerOptions, LedgerTransaction } from '../ledger';
import { periodOf } from '../period';
import { TransactionForm, TransactionSave } from './transaction-form';

const account = (id: string, extra: Partial<LedgerAccount> = {}): LedgerAccount => ({
  id, version: 1, name: id, type: 'Fund', currencyCode: 'COP', personId: null, isActive: true,
  cash: 0, credit: 0, pendingCash: 0, pendingCredit: 0, ...extra,
});

const options: LedgerOptions = {
  currencies: [{ code: 'COP', decimalDigits: 2 }, { code: 'USD', decimalDigits: 2 }],
  accounts: [account('common'), account('trips'), account('old', { isActive: false }), account('usd', { currencyCode: 'USD' }), account('laura', { type: 'Person' })],
  categories: [{ id: 'food', version: 1, name: 'Food', isActive: true }],
  locations: [], events: [], actors: [{ personId: 7, name: 'Me' }], currentPersonId: 7, closedPeriods: [],
};

describe('TransactionForm', () => {
  let fixture: ComponentFixture<TransactionForm>;
  let form: TransactionForm;
  let saved: TransactionSave[];

  const create = async (inputs: Record<string, unknown> = {}) => {
    TestBed.configureTestingModule({ imports: [TransactionForm], providers: provideTestApp() });
    fixture = TestBed.createComponent(TransactionForm);
    fixture.componentRef.setInput('options', options);
    for (const [key, value] of Object.entries(inputs)) fixture.componentRef.setInput(key, value);
    form = fixture.componentInstance;
    saved = [];
    form.saved.subscribe((s) => saved.push(s));
    await fixture.whenStable();
  };

  it('saves an expense in minor units, done by the current person', async () => {
    await create();
    form.form.patchValue({ accountId: 'common', categoryId: 'food', amount: '22.500', description: 'Lunch', date: new Date(2026, 11, 5) });
    form.submit(false);

    expect(saved[0].data).toMatchObject({ type: 'Expense', amount: 2250000, date: '2026-12-05', actorPersonId: 7, targetAccountId: null, status: 'Confirmed' });
  });

  it('does not save without a category, a readable amount or a target account', async () => {
    await create();
    form.form.patchValue({ accountId: 'common', amount: '100', description: 'Lunch' });
    form.submit(false);
    form.form.patchValue({ categoryId: 'food', amount: '1.23.4' });
    form.submit(false);
    form.form.patchValue({ type: 'Transfer', amount: '100' });
    form.submit(false);

    expect(saved).toEqual([]);
    expect(form.invalidMessage()).toBe('household.form.missing');
  });

  it('offers only accounts the server would accept', async () => {
    await create();
    const ids = (list: LedgerAccount[]) => list.map((a) => a.id);
    expect(ids(form.accounts())).toEqual(['common', 'trips', 'usd']);

    form.form.patchValue({ type: 'Loan', accountId: 'common' });
    expect(ids(form.accounts())).toContain('laura');
    expect(ids(form.targets())).toEqual(['trips', 'laura']);
  });

  it('accepts a negative adjustment with only a credit value', async () => {
    await create();
    form.form.patchValue({ type: 'Adjustment', accountId: 'laura', credit: '-3.000.000', description: 'Paid back' });
    form.submit(false);

    expect(saved[0].data).toMatchObject({ amount: 0, credit: -300000000 });
  });

  it('keeps the common fields for the next transaction', async () => {
    await create();
    form.form.patchValue({ accountId: 'common', categoryId: 'food', amount: '100', description: 'Lunch' });
    form.prepareNext();

    expect(form.form.getRawValue()).toMatchObject({ accountId: 'common', categoryId: 'food', amount: '', description: '' });
  });

  it('shows an existing transaction as it was saved', async () => {
    const transaction: LedgerTransaction = {
      id: 't', version: 3, type: 'Transfer', status: 'Pending', date: '2020-02-01', periodCode: 202001, periodClosed: false,
      amount: 12345, credit: 0, description: 'Move', comments: null, actorPersonId: null, actorName: null, categoryId: null,
      categoryName: null, locationId: null, locationName: null, eventId: null, eventName: null,
      entries: [
        { accountId: 'old', accountName: 'old', currencyCode: 'COP', cash: -12345, credit: 0 },
        { accountId: 'trips', accountName: 'trips', currencyCode: 'COP', cash: 12345, credit: 0 },
      ],
    };
    await create({ transaction });

    expect(form.accounts().map((a) => a.id)).toContain('old');
    expect(form.periods()).toContain(202001);
    form.submit(false);
    expect(saved[0].data).toMatchObject({
      version: 3, accountId: 'old', targetAccountId: 'trips', amount: 12345, date: '2020-02-01', periodCode: 202001, status: 'Pending', actorPersonId: null,
    });
  });

  it('suggests the month of the date until the user picks a period', async () => {
    await create();
    const lastMonth = new Date();
    lastMonth.setDate(0);
    form.onDateChange(lastMonth);
    expect(form.form.value.periodCode).toBe(periodOf(lastMonth));

    form.form.controls.periodCode.markAsDirty();
    form.onDateChange(new Date());
    expect(form.form.value.periodCode).toBe(periodOf(lastMonth));
  });
});
