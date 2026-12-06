import { inject } from '@angular/core';
import { CanActivateFn, Router, Routes } from '@angular/router';
import { adminGuard, authGuard, guestGuard, ownerGuard, tenantGuard } from './core/auth/auth.guard';
import { FeatureCodes, FeatureFlagsService } from './core/features/feature-flags.service';
import { map } from 'rxjs';

/** Add-on pages: hidden (redirect home) when the feature is off. The API enforces it too. */
const featureGuard =
  (code: string): CanActivateFn =>
  () => {
    const features = inject(FeatureFlagsService);
    const router = inject(Router);
    return features.ensureLoaded().pipe(map(() => (features.isEnabled(code) ? true : router.createUrlTree(['/']))));
  };

export const routes: Routes = [
  { path: 'login', canActivate: [guestGuard], loadComponent: () => import('./features/auth/login.page').then((m) => m.LoginPage) },
  { path: 'register', canActivate: [guestGuard], loadComponent: () => import('./features/auth/register.page').then((m) => m.RegisterPage) },
  { path: 'pricing', loadComponent: () => import('./features/auth/pricing.page').then((m) => m.PricingPage) },

  // Print views: no shell, they print themselves.
  {
    path: 'print',
    canActivate: [authGuard],
    children: [
      { path: 'contract/:id', loadComponent: () => import('./features/print/print.pages').then((m) => m.PrintContractPage) },
      { path: 'receipt/:id', loadComponent: () => import('./features/print/print.pages').then((m) => m.PrintReceiptPage) },
      { path: 'receipts', loadComponent: () => import('./features/print/print.pages').then((m) => m.PrintReceiptsPage) },
      { path: 'estimate', loadComponent: () => import('./features/print/print.pages').then((m) => m.PrintEstimatePage) },
    ],
  },

  // Platform admin area.
  {
    path: 'admin',
    canActivate: [authGuard, adminGuard],
    loadComponent: () => import('./layout/shell').then((m) => m.Shell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'overview' },
      { path: 'overview', loadComponent: () => import('./features/admin/admin.pages').then((m) => m.AdminOverviewPage) },
      { path: 'tenants', loadComponent: () => import('./features/admin/admin.pages').then((m) => m.AdminTenantsPage) },
      { path: 'pricing', loadComponent: () => import('./features/admin/pricing.page').then((m) => m.AdminPricingPage) },
      { path: 'feedback', loadComponent: () => import('./features/admin/admin.pages').then((m) => m.AdminFeedbackPage) },
    ],
  },

  // Merchant app.
  {
    path: '',
    canActivate: [authGuard, tenantGuard],
    loadComponent: () => import('./layout/shell').then((m) => m.Shell),
    children: [
      { path: '', loadComponent: () => import('./features/dashboard/dashboard.page').then((m) => m.DashboardPage) },
      { path: 'collections', loadComponent: () => import('./features/sales/sales-lists.page').then((m) => m.CollectionsPage) },
      { path: 'calculator', loadComponent: () => import('./features/sales/calculator.page').then((m) => m.CalculatorPage) },
      { path: 'sales', loadComponent: () => import('./features/sales/sales-lists.page').then((m) => m.SalesPage) },
      { path: 'sales/new', loadComponent: () => import('./features/sales/new-sale.page').then((m) => m.NewSalePage) },
      { path: 'sales/legacy', loadComponent: () => import('./features/sales/legacy-contract.page').then((m) => m.LegacyContractPage) },
      { path: 'sales/:id', loadComponent: () => import('./features/sales/sale-detail.page').then((m) => m.SaleDetailPage) },
      { path: 'payments', loadComponent: () => import('./features/sales/sales-lists.page').then((m) => m.PaymentsPage) },
      { path: 'customers', loadComponent: () => import('./features/customers/customers.page').then((m) => m.CustomersPage) },
      { path: 'customers/:id', loadComponent: () => import('./features/customers/customers.page').then((m) => m.CustomerDetailPage) },
      { path: 'products', loadComponent: () => import('./features/products/products.page').then((m) => m.ProductsPage) },
      {
        path: 'inventory',
        canActivate: [featureGuard(FeatureCodes.Inventory)],
        loadComponent: () => import('./features/inventory/inventory.page').then((m) => m.InventoryPage),
      },
      {
        path: 'reports',
        canActivate: [ownerGuard, featureGuard(FeatureCodes.ProfitReports)],
        children: [
          { path: '', pathMatch: 'full', redirectTo: 'profit' },
          { path: 'profit', loadComponent: () => import('./features/reports/reports.pages').then((m) => m.ProfitPage) },
          { path: 'transactions', loadComponent: () => import('./features/reports/reports.pages').then((m) => m.TransactionsPage) },
        ],
      },
      { path: 'imports', canActivate: [ownerGuard], loadComponent: () => import('./features/imports/imports.page').then((m) => m.ImportsPage) },
      { path: 'feedback', loadComponent: () => import('./features/support/feedback').then((m) => m.MyFeedbackPage) },
      {
        path: 'settings',
        canActivate: [ownerGuard],
        loadComponent: () => import('./features/settings/settings.pages').then((m) => m.SettingsPage),
        children: [
          { path: '', pathMatch: 'full', redirectTo: 'subscription' },
          { path: 'subscription', loadComponent: () => import('./features/settings/subscription.page').then((m) => m.SubscriptionPage) },
          { path: 'users', loadComponent: () => import('./features/settings/settings.pages').then((m) => m.UsersPage) },
          { path: 'plans', loadComponent: () => import('./features/settings/settings.pages').then((m) => m.PlansPage) },
          { path: 'inventory', loadComponent: () => import('./features/settings/settings.pages').then((m) => m.InventorySettingsPage) },
        ],
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
