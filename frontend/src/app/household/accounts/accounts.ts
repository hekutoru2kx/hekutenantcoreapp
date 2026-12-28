import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule } from '@jsverse/transloco';
import { HouseholdPage } from '../household-page';
import { ACCOUNT_TYPES, LedgerAccount, LedgerAccountType, LedgerOptions } from '../ledger';

@Component({
  selector: 'app-ledger-accounts',
  imports: [
    ReactiveFormsModule, MatButtonModule, MatCardModule, MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule,
    MatSelectModule, MatSlideToggleModule, MatTableModule, MatTooltipModule, TranslocoModule,
  ],
  templateUrl: './accounts.html',
  styleUrl: '../household.scss',
})
export class LedgerAccountsPage extends HouseholdPage implements OnInit {
  private fb = inject(NonNullableFormBuilder);

  types = ACCOUNT_TYPES;
  columns = ['name', 'type', 'cash', 'credit', 'pending', 'actions'];
  options = signal<LedgerOptions | null>(null);
  showForm = signal(false);
  editing = signal<LedgerAccount | null>(null);
  saving = signal(false);

  // One line per currency: amounts in different currencies can't be added up.
  totals = computed(() => {
    const byCurrency = new Map<string, number>();
    for (const a of this.options()?.accounts ?? []) byCurrency.set(a.currencyCode, (byCurrency.get(a.currencyCode) ?? 0) + a.cash);
    return [...byCurrency].map(([code, cash]) => this.money(cash, code) + ' ' + code);
  });

  form = this.fb.group({
    name: ['', [Validators.required, Validators.maxLength(100)]],
    type: this.fb.control<LedgerAccountType>('Fund'),
    currencyCode: 'COP',
    personId: this.fb.control<number | null>(null),
    isActive: true,
  });

  ngOnInit(): void {
    this.load();
  }

  openForm(account: LedgerAccount | null): void {
    this.errorMessage.set(null);
    this.editing.set(account);
    this.form.reset();
    if (account) {
      const { name, type, currencyCode, personId, isActive } = account;
      this.form.setValue({ name, type, currencyCode, personId, isActive });
    }
    this.showForm.set(true);
  }

  save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;

    this.saving.set(true);
    this.ledger.saveAccount({ ...this.form.getRawValue(), version: this.editing()?.version ?? 0 }, this.editing()?.id).subscribe({
      next: () => {
        this.saving.set(false);
        this.showForm.set(false);
        this.load();
      },
      error: (err) => {
        this.saving.set(false);
        this.showError(err, 'common.saveError');
      },
    });
  }

  remove(account: LedgerAccount): void {
    this.confirm('household.deleteTitle', 'household.deleteMessage', { name: account.name }, 'household.delete').subscribe(() =>
      this.ledger.deleteAccount(account).subscribe({
        next: () => {
          this.showForm.set(false);
          this.load();
        },
        error: (err) => this.showError(err, 'common.deleteError'),
      }),
    );
  }

  private load(): void {
    this.loading.set(true);
    this.errorMessage.set(null);
    this.ledger.getOptions().subscribe({
      next: (options) => {
        this.setCurrencies(options.currencies);
        this.options.set(options);
        this.loading.set(false);
      },
      error: (err) => this.showError(err, 'common.loadError'),
    });
  }
}
