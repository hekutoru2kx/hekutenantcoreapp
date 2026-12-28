import { Routes } from '@angular/router';
import { authGuard } from '../guards/auth-guard';
import { claimGuard } from '../guards/claim-guard';
import { tenantGuard } from '../guards/tenant-guard';
import { HouseholdShell } from './household-shell';

// Loaded only when someone opens the module, so it adds nothing to the app's first download.
export const householdRoutes: Routes = [
  {
    path: '',
    component: HouseholdShell,
    canActivate: [authGuard, tenantGuard, claimGuard('LedgerPermission', 'Read')],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'transactions' },
      { path: 'transactions', loadComponent: () => import('./transactions/transactions').then((m) => m.LedgerTransactionsPage) },
      { path: 'accounts', loadComponent: () => import('./accounts/accounts').then((m) => m.LedgerAccountsPage) },
      { path: 'periods', loadComponent: () => import('./periods/periods').then((m) => m.LedgerPeriodsPage) },
      { path: 'reports', loadComponent: () => import('./reports/reports').then((m) => m.LedgerReportsPage) },
      {
        path: 'import',
        canActivate: [claimGuard('LedgerPermission', 'ManageSetup'), claimGuard('LedgerPermission', 'Create')],
        loadComponent: () => import('./import/import').then((m) => m.LedgerImportPage),
      },
      { path: 'setup', loadComponent: () => import('./setup/setup').then((m) => m.LedgerSetupPage) },
    ],
  },
];
