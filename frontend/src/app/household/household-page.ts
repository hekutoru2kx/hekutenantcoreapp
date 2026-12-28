import { Directive, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { TranslocoService } from '@jsverse/transloco';
import { Observable, filter } from 'rxjs';
import { Auth } from '../services/auth';
import { ConfirmDialog } from '../components/confirm-dialog/confirm-dialog';
import { Ledger } from './ledger';
import { formatMoney } from './money';
import { formatPeriod } from './period';

// What every household screen shares: the error line, permissions, money text and "are you sure?".
@Directive()
export abstract class HouseholdPage {
  protected ledger = inject(Ledger);
  protected transloco = inject(TranslocoService);
  private auth = inject(Auth);
  private dialog = inject(MatDialog);

  errorMessage = signal<string | null>(null);
  loading = signal(false);
  private digits = signal<Record<string, number>>({});

  formatPeriod = formatPeriod;

  can(action: string): boolean {
    return this.auth.hasClaim('LedgerPermission', action);
  }

  setCurrencies(currencies: { code: string; decimalDigits: number }[]): void {
    this.digits.set(Object.fromEntries(currencies.map((c) => [c.code, c.decimalDigits])));
  }

  digitsOf(currencyCode: string): number {
    return this.digits()[currencyCode] ?? 2;
  }

  money(minor: number, currencyCode: string): string {
    return formatMoney(minor, currencyCode, this.digitsOf(currencyCode), this.transloco.getActiveLang());
  }

  protected showError(err: { error?: unknown }, fallbackKey: string): void {
    this.loading.set(false);
    this.errorMessage.set((err.error as string) || this.transloco.translate(fallbackKey));
  }

  protected confirm(titleKey: string, messageKey: string, params: Record<string, unknown>, confirmKey: string): Observable<boolean> {
    return this.dialog
      .open(ConfirmDialog, {
        data: {
          title: this.transloco.translate(titleKey),
          message: this.transloco.translate(messageKey, params),
          confirmLabel: this.transloco.translate(confirmKey),
          cancelLabel: this.transloco.translate('household.cancel'),
        },
      })
      .afterClosed()
      .pipe(filter((confirmed): confirmed is true => confirmed === true));
  }
}
