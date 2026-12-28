import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import en from '../../../public/i18n/en.json';
import es from '../../../public/i18n/es.json';
import { provideTestApp } from '../testing/test-providers';
import { LedgerAccountsPage } from './accounts/accounts';
import { HouseholdShell } from './household-shell';
import { LedgerImportPage } from './import/import';
import { LedgerPeriodsPage } from './periods/periods';
import { LedgerReportsPage } from './reports/reports';
import { LedgerSetupPage } from './setup/setup';
import { LedgerTransactionsPage } from './transactions/transactions';

const keys = (value: unknown, path = ''): string[] =>
  typeof value === 'object' && value ? Object.entries(value).flatMap(([k, v]) => keys(v, `${path}.${k}`)) : [path];

describe('household pages', () => {
  it.each<[string, Type<unknown>]>([
    ['shell', HouseholdShell], ['transactions', LedgerTransactionsPage], ['accounts', LedgerAccountsPage],
    ['periods', LedgerPeriodsPage], ['setup', LedgerSetupPage], ['import', LedgerImportPage], ['reports', LedgerReportsPage],
  ])('creates %s', async (_, page) => {
    TestBed.configureTestingModule({ imports: [page], providers: provideTestApp() });
    const fixture = TestBed.createComponent(page);
    await fixture.whenStable();
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('has the same texts in both languages', () => expect(keys(es.household)).toEqual(keys(en.household)));
});
