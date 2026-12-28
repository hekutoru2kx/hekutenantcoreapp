import { Component, OnInit, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule } from '@jsverse/transloco';
import { LatestRequest } from '../../shared/latest-request';
import { HouseholdPage } from '../household-page';
import { CatalogItem, LedgerCatalog } from '../ledger';

// The household's own lists: categories, locations and events. They share one screen because
// they are all just a name that can be active or not.
@Component({
  selector: 'app-ledger-setup',
  imports: [
    ReactiveFormsModule, MatButtonModule, MatButtonToggleModule, MatCardModule, MatFormFieldModule, MatIconModule, MatInputModule,
    MatProgressBarModule, MatSlideToggleModule, MatTableModule, MatTooltipModule, TranslocoModule,
  ],
  templateUrl: './setup.html',
  styleUrl: '../household.scss',
})
export class LedgerSetupPage extends HouseholdPage implements OnInit {
  private fb = inject(NonNullableFormBuilder);
  private listRequest = new LatestRequest();

  catalogs: LedgerCatalog[] = ['categories', 'locations', 'events'];
  columns = ['name', 'status', 'actions'];
  catalog = signal<LedgerCatalog>('categories');
  items = signal<CatalogItem[]>([]);
  editing = signal<CatalogItem | null>(null);
  saving = signal(false);

  form = this.fb.group({
    name: ['', [Validators.required, Validators.maxLength(100)]],
    isActive: true,
  });

  ngOnInit(): void {
    this.load();
  }

  choose(catalog: LedgerCatalog): void {
    this.catalog.set(catalog);
    this.items.set([]);
    this.edit(null);
    this.load();
  }

  edit(item: CatalogItem | null): void {
    this.errorMessage.set(null);
    this.editing.set(item);
    this.form.reset(item ? { name: item.name, isActive: item.isActive } : undefined);
  }

  save(): void {
    if (this.form.invalid) return;

    this.saving.set(true);
    const editing = this.editing();
    this.ledger.saveCatalogItem(this.catalog(), { ...this.form.getRawValue(), version: editing?.version ?? 0 }, editing?.id).subscribe({
      next: () => {
        this.saving.set(false);
        this.edit(null);
        this.load();
      },
      error: (err) => {
        this.saving.set(false);
        this.showError(err, 'common.saveError');
      },
    });
  }

  remove(item: CatalogItem): void {
    this.confirm('household.deleteTitle', 'household.deleteMessage', { name: item.name }, 'household.delete').subscribe(() =>
      this.ledger.deleteCatalogItem(this.catalog(), item).subscribe({
        next: () => {
          this.edit(null);
          this.load();
        },
        error: (err) => this.showError(err, 'common.deleteError'),
      }),
    );
  }

  private load(): void {
    this.loading.set(true);
    this.listRequest.run(this.ledger.getCatalog(this.catalog()), {
      next: (items) => {
        this.items.set(items);
        this.loading.set(false);
      },
      error: (err) => this.showError(err, 'common.loadError'),
    });
  }
}
