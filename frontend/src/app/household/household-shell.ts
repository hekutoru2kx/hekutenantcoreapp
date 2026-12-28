import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { MatTabsModule } from '@angular/material/tabs';
import { TranslocoModule } from '@jsverse/transloco';

@Component({
  selector: 'app-household-shell',
  imports: [RouterLink, RouterLinkActive, RouterOutlet, MatTabsModule, TranslocoModule],
  template: `
    <nav mat-tab-nav-bar [tabPanel]="panel">
      @for (tab of tabs; track tab) {
        <a mat-tab-link [routerLink]="tab" routerLinkActive #link="routerLinkActive" [active]="link.isActive">
          {{ 'household.' + tab + '.title' | transloco }}
        </a>
      }
    </nav>
    <mat-tab-nav-panel #panel>
      <router-outlet />
    </mat-tab-nav-panel>
  `,
})
export class HouseholdShell {
  tabs = ['transactions', 'accounts', 'periods', 'reports', 'setup'];
}
