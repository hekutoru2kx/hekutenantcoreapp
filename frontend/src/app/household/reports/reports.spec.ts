import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { provideTestApp } from '../../testing/test-providers';
import { LedgerReportsPage } from './reports';
import { niceScale } from './scale';

const amounts = (income: number, expense: number, other: number) => ({ income, expense, other });
const report = {
  firstPeriod: 202211, lastPeriod: 202612,
  currencies: [{
    currencyCode: 'COP', total: amounts(1000, 400, -100),
    groups: [{ id: 'food', name: 'Food', amounts: amounts(0, 300, 0) }, { id: null, name: null, amounts: amounts(1000, 100, -100) }],
    periods: [{ code: 202611, amounts: amounts(1000, 100, 0) }, { code: 202612, amounts: amounts(0, 300, -100) }],
  }],
};

function open() {
  TestBed.configureTestingModule({ imports: [LedgerReportsPage], providers: provideTestApp() });
  const fixture = TestBed.createComponent(LedgerReportsPage);
  fixture.detectChanges();
  return { fixture, page: fixture.componentInstance, http: TestBed.inject(HttpTestingController) };
}

describe('LedgerReportsPage', () => {
  it('shows this year by category, with a bar for each group and month', async () => {
    const { fixture, page, http } = open();
    const request = http.expectOne((r) => r.url.endsWith('/reports/summary'));
    const year = new Date().getFullYear();
    expect([request.request.params.get('fromPeriod'), request.request.params.get('toPeriod')]).toEqual([`${year}01`, `${year}12`]);
    expect(request.request.params.get('groupBy')).toBe('Category');

    request.flush(report);
    await fixture.whenStable();
    const element: HTMLElement = fixture.nativeElement;
    expect(element.querySelectorAll('.month').length).toBe(2);
    expect([...element.querySelectorAll<HTMLElement>('.bar')].map((b) => Math.round(parseFloat(b.style.width)))).toEqual([100, 33]);
    expect(element.querySelectorAll('.report-table a').length).toBe(1); // "No category" has no list to open.
    expect(page.years().at(-1)).toBe('2022');
  });

  it('opens the transactions behind a number', () => {
    const { page } = open();
    page.filters.patchValue({ range: 'custom', from: 202612, to: 202601, groupBy: 'Event' });
    expect(page.linkTo('trip', 'Expense')).toMatchObject({ fromPeriod: 202601, toPeriod: 202612, eventId: 'trip', type: 'Expense', status: 'Confirmed' });
    page.filters.patchValue({ range: 'all' });
    expect(page.linkToPeriod(202611)).toMatchObject({ fromPeriod: null, toPeriod: null, periodCode: 202611 });
  });

  it('keeps the filters in the address and asks again', async () => {
    const { page, http } = open();
    http.expectOne((r) => r.url.endsWith('/reports/summary')).flush(report);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate');
    page.filters.patchValue({ range: 'all', categoryId: 'food' });
    await new Promise((done) => setTimeout(done, 150));
    expect(http.expectOne((r) => r.url.endsWith('/reports/summary')).request.params.has('fromPeriod')).toBe(false);
    expect(navigate.mock.calls[0][1]?.queryParams).toMatchObject({ range: 'all', categoryId: 'food' });
  });

  it('lists the debts, also without the other account', async () => {
    const { fixture, page, http } = open();
    page.show('debts');
    http.expectOne((r) => r.url.endsWith('/reports/debts')).flush([
      { currencyCode: 'COP', debtor: 'Common', creditor: 'Trips', amount: 400 }, { currencyCode: 'COP', debtor: null, creditor: 'Cattle', amount: 6 },
    ]);
    await fixture.whenStable();
    expect(fixture.nativeElement.querySelectorAll('.report-table tr').length).toBe(3);
    expect(fixture.nativeElement.textContent).toContain('household.reports.unknown');
  });
});

describe('niceScale', () => {
  it.each([[0, 1], [4, 4], [27, 30], [2_400_000, 3_000_000], [1_000_000, 1_000_000]])('covers %d with %d', (largest, top) =>
    expect(niceScale(largest).top).toBe(top));
});
