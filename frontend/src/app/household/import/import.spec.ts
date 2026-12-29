import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideTestApp } from '../../testing/test-providers';
import { ImportResult } from '../ledger';
import { LedgerImportPage } from './import';

const result: ImportResult = {
  rowCount: 3, alreadyImportedRows: 1, newRows: 2, transactionCount: 2, transactionsByType: { Expense: 2 }, accounts: [],
  newCategories: ['Food'], newLocations: [], newEvents: [], people: [{ personId: 7, name: 'Andrés H' }], periodsToClose: [202601], notes: [],
  actors: [{ name: 'Andrés', rowCount: 1, suggestedPersonId: 7 }, { name: 'Laura', rowCount: 1, suggestedPersonId: null }], currencyCode: 'COP',
};

describe('LedgerImportPage', () => {
  it('previews the file first and imports with the chosen people', async () => {
    TestBed.configureTestingModule({ imports: [LedgerImportPage], providers: provideTestApp() });
    const fixture = TestBed.createComponent(LedgerImportPage);
    const http = TestBed.inject(HttpTestingController);
    const page = fixture.componentInstance;

    page.choose({ files: [new File(['x'], 'a.xlsx')], value: 'a.xlsx' } as unknown as HTMLInputElement);
    http.expectOne((r) => r.url.endsWith('/import/preview')).flush(result);
    await fixture.whenStable();
    expect(page.actors()).toEqual({ Andrés: 7, Laura: 'none' });
    expect(page.done()).toBe(false);

    page.run();
    const request = http.expectOne((r) => r.url.endsWith('/import'));
    expect(JSON.parse(request.request.body.get('actors'))).toEqual([
      { name: 'Andrés', personId: 7, createPerson: false },
      { name: 'Laura', personId: null, createPerson: false },
    ]);
    request.flush(result);
    expect(page.done()).toBe(true);
  });
});
