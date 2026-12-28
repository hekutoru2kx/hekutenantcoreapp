import { Service, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';

export type LedgerAccountType = 'Fund' | 'Investment' | 'Person';
export type LedgerTransactionType = 'Income' | 'Expense' | 'Transfer' | 'Loan' | 'Repayment' | 'Adjustment';
export type LedgerTransactionStatus = 'Pending' | 'Confirmed';
export type LedgerCatalog = 'categories' | 'locations' | 'events';

export const ACCOUNT_TYPES: LedgerAccountType[] = ['Fund', 'Investment', 'Person'];
export const TRANSACTION_TYPES: LedgerTransactionType[] = ['Expense', 'Income', 'Transfer', 'Loan', 'Repayment', 'Adjustment'];

export const needsTarget = (type: LedgerTransactionType): boolean =>
  type === 'Transfer' || type === 'Loan' || type === 'Repayment';
export const needsCategory = (type: LedgerTransactionType): boolean => type === 'Income' || type === 'Expense';
export const isDebt = (type: LedgerTransactionType): boolean => type === 'Loan' || type === 'Repayment';

export interface Currency {
  code: string;
  decimalDigits: number;
}

export interface LedgerAccount {
  id: string;
  version: number;
  name: string;
  type: LedgerAccountType;
  currencyCode: string;
  personId: number | null;
  isActive: boolean;
  cash: number;
  credit: number;
  pendingCash: number;
  pendingCredit: number;
}

export type SaveLedgerAccount = Pick<LedgerAccount, 'version' | 'name' | 'type' | 'currencyCode' | 'personId' | 'isActive'>;

export interface CatalogItem {
  id: string;
  version: number;
  name: string;
  isActive: boolean;
}

export interface LedgerActor {
  personId: number;
  name: string;
}

export interface LedgerOptions {
  currencies: Currency[];
  accounts: LedgerAccount[];
  categories: CatalogItem[];
  locations: CatalogItem[];
  events: CatalogItem[];
  actors: LedgerActor[];
  currentPersonId: number | null;
  closedPeriods: number[];
}

export interface LedgerEntry {
  accountId: string;
  accountName: string;
  currencyCode: string;
  cash: number;
  credit: number;
}

export interface SaveLedgerTransaction {
  version: number;
  type: LedgerTransactionType;
  status: LedgerTransactionStatus;
  date: string;
  periodCode: number;
  accountId: string;
  targetAccountId: string | null;
  amount: number;
  credit: number;
  description: string;
  comments: string | null;
  actorPersonId: number | null;
  categoryId: string | null;
  locationId: string | null;
  eventId: string | null;
}

export interface LedgerTransaction extends Omit<SaveLedgerTransaction, 'accountId' | 'targetAccountId'> {
  id: string;
  periodClosed: boolean;
  actorName: string | null;
  categoryName: string | null;
  locationName: string | null;
  eventName: string | null;
  entries: LedgerEntry[];
}

export interface LedgerPeriod {
  code: number;
  status: 'Open' | 'Closed';
  closedAt: string | null;
  transactionCount: number;
  pendingCount: number;
  totals: { currencyCode: string; income: number; expense: number }[];
}

export interface PagedTransactions {
  items: LedgerTransaction[];
  totalCount: number;
}

export type ReportGroupBy = 'Category' | 'Event' | 'Period' | 'Location' | 'Actor' | 'Account';
export const REPORT_GROUPS: ReportGroupBy[] = ['Category', 'Event', 'Period', 'Location', 'Actor', 'Account'];

// other: money moved without being income or expense; income - expense + other is the change in the money.
export interface ReportAmounts {
  income: number;
  expense: number;
  other: number;
}

export interface ReportGroup {
  id: string | null;
  name: string | null;
  amounts: ReportAmounts;
}

export interface ReportCurrency {
  currencyCode: string;
  total: ReportAmounts;
  groups: ReportGroup[];
  periods: { code: number; amounts: ReportAmounts }[];
}

export interface LedgerReport {
  firstPeriod: number | null;
  lastPeriod: number | null;
  currencies: ReportCurrency[];
}

export interface LedgerDebt {
  currencyCode: string;
  debtor: string | null;
  creditor: string | null;
  amount: number;
}

type Query = Record<string, string | number | null | undefined>;

export interface ImportActorChoice {
  name: string;
  personId: number | null;
  createPerson: boolean;
}

export interface ImportResult {
  rowCount: number;
  alreadyImportedRows: number;
  newRows: number;
  transactionCount: number;
  transactionsByType: Partial<Record<LedgerTransactionType, number>>;
  accounts: { name: string; type: LedgerAccountType; isNew: boolean; cash: number; credit: number }[];
  newCategories: string[];
  newLocations: string[];
  newEvents: string[];
  actors: { name: string; rowCount: number; suggestedPersonId: number | null }[];
  people: LedgerActor[];
  periodsToClose: number[];
  notes: { row: number; message: string; skipped: boolean }[];
  currencyCode: string;
}

@Service()
export class Ledger {
  private http = inject(HttpClient);
  private url = `${environment.apiUrl}/household/ledger`;

  getOptions(): Observable<LedgerOptions> {
    return this.http.get<LedgerOptions>(`${this.url}/options`);
  }

  getTransactions(query: Query): Observable<PagedTransactions> {
    return this.http.get<PagedTransactions>(`${this.url}/transactions`, { params: this.toParams(query) });
  }

  getReport(query: Query): Observable<LedgerReport> {
    return this.http.get<LedgerReport>(`${this.url}/reports/summary`, { params: this.toParams(query) });
  }

  getDebts(): Observable<LedgerDebt[]> {
    return this.http.get<LedgerDebt[]>(`${this.url}/reports/debts`);
  }

  saveTransaction(data: SaveLedgerTransaction, id?: string): Observable<LedgerTransaction> {
    return this.save<LedgerTransaction>('transactions', data, id);
  }

  deleteTransaction(item: { id: string; version: number }): Observable<void> {
    return this.delete('transactions', item);
  }

  getAccounts(): Observable<LedgerAccount[]> {
    return this.http.get<LedgerAccount[]>(`${this.url}/accounts`);
  }

  saveAccount(data: SaveLedgerAccount, id?: string): Observable<LedgerAccount> {
    return this.save<LedgerAccount>('accounts', data, id);
  }

  deleteAccount(item: LedgerAccount): Observable<void> {
    return this.delete('accounts', item);
  }

  getCatalog(catalog: LedgerCatalog): Observable<CatalogItem[]> {
    return this.http.get<CatalogItem[]>(`${this.url}/catalogs/${catalog}`);
  }

  saveCatalogItem(catalog: LedgerCatalog, data: Omit<CatalogItem, 'id'>, id?: string): Observable<CatalogItem> {
    return this.save<CatalogItem>(`catalogs/${catalog}`, data, id);
  }

  deleteCatalogItem(catalog: LedgerCatalog, item: CatalogItem): Observable<void> {
    return this.delete(`catalogs/${catalog}`, item);
  }

  getPeriods(): Observable<LedgerPeriod[]> {
    return this.http.get<LedgerPeriod[]>(`${this.url}/periods`);
  }

  setPeriodClosed(code: number, closed: boolean): Observable<void> {
    return this.http.post<void>(`${this.url}/periods/${code}/${closed ? 'close' : 'reopen'}`, {});
  }

  // Says what importing the file would do, without changing anything.
  previewImport(file: File): Observable<ImportResult> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<ImportResult>(`${this.url}/import/preview`, form);
  }

  import(file: File, actors: ImportActorChoice[]): Observable<ImportResult> {
    const form = new FormData();
    form.append('file', file);
    form.append('actors', JSON.stringify(actors));
    return this.http.post<ImportResult>(`${this.url}/import`, form);
  }

  // Empty filters are left out of the request.
  private toParams(query: Query): HttpParams {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query)) {
      if (value !== null && value !== undefined && value !== '') params = params.set(key, value);
    }
    return params;
  }

  private save<T>(path: string, data: unknown, id?: string): Observable<T> {
    return id ? this.http.put<T>(`${this.url}/${path}/${id}`, data) : this.http.post<T>(`${this.url}/${path}`, data);
  }

  private delete(path: string, item: { id: string; version: number }): Observable<void> {
    return this.http.delete<void>(`${this.url}/${path}/${item.id}`, { params: { version: item.version } });
  }
}
