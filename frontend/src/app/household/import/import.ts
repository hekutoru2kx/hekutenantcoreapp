import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule } from '@jsverse/transloco';
import { Auth } from '../../services/auth';
import { HouseholdPage } from '../household-page';
import { ImportActorChoice, ImportResult, LedgerTransactionType } from '../ledger';

@Component({
  selector: 'app-ledger-import',
  imports: [
    RouterLink, MatButtonModule, MatCardModule, MatFormFieldModule, MatIconModule, MatProgressBarModule, MatSelectModule, TranslocoModule,
  ],
  templateUrl: './import.html',
  styleUrl: '../household.scss',
})
export class LedgerImportPage extends HouseholdPage {
  canCreatePeople = inject(Auth).hasClaim('PersonsPermission', 'Create');

  file = signal<File | null>(null);
  result = signal<ImportResult | null>(null);
  done = signal(false);
  // By name in the sheet: a person's id, 'new' or 'none'.
  actors = signal<Record<string, number | 'new' | 'none'>>({});

  types = computed(() => Object.entries(this.result()?.transactionsByType ?? {}) as [LedgerTransactionType, number][]);
  newLists = computed(() => {
    const r = this.result();
    return r ? [
      { key: 'household.setup.categories', names: r.newCategories },
      { key: 'household.setup.locations', names: r.newLocations },
      { key: 'household.setup.events', names: r.newEvents },
    ].filter((l) => l.names.length) : [];
  });
  periods = computed(() => (this.result()?.periodsToClose ?? []).map(this.formatPeriod).join(', '));

  choose(input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = ''; // so choosing the same file again, after changing it, is noticed
    if (!file) return;

    this.file.set(file);
    this.result.set(null);
    this.done.set(false);
    this.start();
    this.ledger.previewImport(file).subscribe({
      next: (result) => {
        this.loading.set(false);
        this.result.set(result);
        this.actors.set(Object.fromEntries(result.actors.map((a) => [a.name, a.suggestedPersonId ?? (this.canCreatePeople ? 'new' : 'none')])));
      },
      error: (err) => this.showError(err, 'common.loadError'),
    });
  }

  setActor(name: string, value: number | 'new' | 'none'): void {
    this.actors.update((all) => ({ ...all, [name]: value }));
  }

  run(): void {
    this.start();
    const choices: ImportActorChoice[] = Object.entries(this.actors()).map(([name, value]) => ({
      name, personId: typeof value === 'number' ? value : null, createPerson: value === 'new',
    }));
    this.ledger.import(this.file()!, choices).subscribe({
      next: (result) => {
        this.loading.set(false);
        this.result.set(result);
        this.done.set(true);
      },
      error: (err) => this.showError(err, 'common.saveError'),
    });
  }

  private start(): void {
    this.loading.set(true);
    this.errorMessage.set(null);
  }
}
