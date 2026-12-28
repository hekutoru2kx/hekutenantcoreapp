import { Component, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { TranslocoModule } from '@jsverse/transloco';
import { HouseholdPage } from '../household-page';
import { LedgerPeriod } from '../ledger';

@Component({
  selector: 'app-ledger-periods',
  imports: [MatButtonModule, MatProgressBarModule, MatTableModule, TranslocoModule],
  templateUrl: './periods.html',
  styleUrl: '../household.scss',
})
export class LedgerPeriodsPage extends HouseholdPage implements OnInit {
  columns = ['code', 'count', 'income', 'expense', 'difference', 'status', 'actions'];
  periods = signal<LedgerPeriod[]>([]);

  ngOnInit(): void {
    this.load();
  }

  setClosed(period: LedgerPeriod, closed: boolean): void {
    const action = closed ? 'close' : 'reopen';
    this.confirm(
      `household.periods.${action}Title`, `household.periods.${action}Message`, { period: this.formatPeriod(period.code) }, `household.periods.${action}`,
    ).subscribe(() =>
      this.ledger.setPeriodClosed(period.code, closed).subscribe({
        next: () => this.load(),
        error: (err) => this.showError(err, 'common.saveError'),
      }),
    );
  }

  private load(): void {
    this.loading.set(true);
    this.errorMessage.set(null);
    this.ledger.getPeriods().subscribe({
      next: (periods) => {
        this.periods.set(periods);
        this.loading.set(false);
      },
      error: (err) => this.showError(err, 'common.loadError'),
    });
  }
}
