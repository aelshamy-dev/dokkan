import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AdminOverview,
  AdminPricing,
  AdminTenant,
  AdminTenantFilter,
  BillingCycle,
  Category,
  CreateLegacyContract,
  CreateSale,
  CreateSaleResult,
  Customer,
  CustomerListItem,
  Dashboard,
  DueItem,
  Feedback,
  FeedbackStatus,
  ImportBatch,
  ImportType,
  InstallmentPlan,
  InsufficientStockMode,
  Paged,
  PaymentListItem,
  PaymentMethod,
  Pricing,
  Product,
  ProfitReport,
  Quote,
  Receipt,
  Sale,
  SaleListItem,
  SaveCustomer,
  SaveProduct,
  SettlementQuote,
  StockMovement,
  StockReportRow,
  Subscription,
  SubscriptionQuote,
  TenantUser,
  Terms,
  TransactionLogItem,
  Usage,
} from './models';

type Query = Record<string, string | number | boolean | null | undefined>;

/** Drops empty values so the API sees only the filters actually set. */
export function toParams(query: Query = {}): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(query)) {
    if (value !== null && value !== undefined && value !== '') params = params.set(key, String(value));
  }
  return params;
}

/** Typed client for the Dokkan API. One method per endpoint; grouped by module. */
export interface DatedValueRequest {
  value: number;
  effectiveFrom: string | null;
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  // ---- Catalog ----
  categories(): Observable<Category[]> {
    return this.http.get<Category[]>('/api/categories');
  }
  saveCategory(name: string, id?: number): Observable<Category> {
    return id ? this.http.put<Category>(`/api/categories/${id}`, { name }) : this.http.post<Category>('/api/categories', { name });
  }
  deleteCategory(id: number): Observable<void> {
    return this.http.delete<void>(`/api/categories/${id}`);
  }
  products(query: Query): Observable<Paged<Product>> {
    return this.http.get<Paged<Product>>('/api/products', { params: toParams(query) });
  }
  product(id: number): Observable<Product> {
    return this.http.get<Product>(`/api/products/${id}`);
  }
  saveProduct(body: SaveProduct, id?: number): Observable<Product> {
    return id ? this.http.put<Product>(`/api/products/${id}`, body) : this.http.post<Product>('/api/products', body);
  }
  deleteProduct(id: number): Observable<void> {
    return this.http.delete<void>(`/api/products/${id}`);
  }
  uploadProductImage(id: number, file: File): Observable<Product> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<Product>(`/api/products/${id}/image`, form);
  }

  // ---- Inventory ----
  stockIn(body: { productId: number; quantity: number; unitCost: number | null; note: string | null }): Observable<StockMovement> {
    return this.http.post<StockMovement>('/api/inventory/stock-in', body);
  }
  stockMovements(query: Query): Observable<Paged<StockMovement>> {
    return this.http.get<Paged<StockMovement>>('/api/inventory/movements', { params: toParams(query) });
  }
  stockReport(lowOnly: boolean): Observable<StockReportRow[]> {
    return this.http.get<StockReportRow[]>('/api/inventory/report', { params: toParams({ lowOnly }) });
  }
  inventorySettings(): Observable<{ insufficientStockMode: InsufficientStockMode }> {
    return this.http.get<{ insufficientStockMode: InsufficientStockMode }>('/api/inventory/settings');
  }
  saveInventorySettings(mode: InsufficientStockMode): Observable<{ insufficientStockMode: InsufficientStockMode }> {
    return this.http.put<{ insufficientStockMode: InsufficientStockMode }>('/api/inventory/settings', { insufficientStockMode: mode });
  }

  // ---- Customers ----
  customers(query: Query): Observable<Paged<CustomerListItem>> {
    return this.http.get<Paged<CustomerListItem>>('/api/customers', { params: toParams(query) });
  }
  customer(id: number): Observable<Customer> {
    return this.http.get<Customer>(`/api/customers/${id}`);
  }
  saveCustomer(body: SaveCustomer, id?: number): Observable<Customer> {
    return id ? this.http.put<Customer>(`/api/customers/${id}`, body) : this.http.post<Customer>('/api/customers', body);
  }
  deleteCustomer(id: number): Observable<void> {
    return this.http.delete<void>(`/api/customers/${id}`);
  }

  // ---- Calculator / plans ----
  quote(price: number, terms: Terms): Observable<Quote> {
    return this.http.post<Quote>('/api/calculator/quote', { price, terms });
  }
  plans(activeOnly = false): Observable<InstallmentPlan[]> {
    return this.http.get<InstallmentPlan[]>('/api/installment-plans', { params: toParams({ activeOnly }) });
  }
  savePlan(body: { name: string; isActive: boolean; terms: Terms }, id?: number): Observable<InstallmentPlan> {
    return id ? this.http.put<InstallmentPlan>(`/api/installment-plans/${id}`, body) : this.http.post<InstallmentPlan>('/api/installment-plans', body);
  }
  deletePlan(id: number): Observable<void> {
    return this.http.delete<void>(`/api/installment-plans/${id}`);
  }

  // ---- Sales ----
  sales(query: Query): Observable<Paged<SaleListItem>> {
    return this.http.get<Paged<SaleListItem>>('/api/sales', { params: toParams(query) });
  }
  sale(id: number): Observable<Sale> {
    return this.http.get<Sale>(`/api/sales/${id}`);
  }
  createSale(body: CreateSale): Observable<CreateSaleResult> {
    return this.http.post<CreateSaleResult>('/api/sales', body);
  }
  cancelSale(id: number, reason: string): Observable<Sale> {
    return this.http.post<Sale>(`/api/sales/${id}/cancel`, { reason });
  }
  createLegacy(body: CreateLegacyContract): Observable<Sale> {
    return this.http.post<Sale>('/api/sales/legacy', body);
  }

  // ---- Payments ----
  payments(query: Query): Observable<Paged<PaymentListItem>> {
    return this.http.get<Paged<PaymentListItem>>('/api/payments', { params: toParams(query) });
  }
  recordPayment(body: { saleId: number; amount: number; paymentDate: string | null; method: PaymentMethod; note: string | null }): Observable<Receipt> {
    return this.http.post<Receipt>('/api/payments', body);
  }
  /** Several contracts of one customer in one go: one receipt per contract, all saved or none. */
  recordBatchPayment(body: { lines: { saleId: number; amount: number }[]; paymentDate: string | null; method: PaymentMethod; note: string | null }): Observable<Receipt[]> {
    return this.http.post<Receipt[]>('/api/payments/batch', body);
  }
  settlementQuote(saleId: number, date?: string | null): Observable<SettlementQuote> {
    return this.http.get<SettlementQuote>(`/api/payments/settlement-quote/${saleId}`, { params: toParams({ date }) });
  }
  settle(body: { saleId: number; settlementDate: string | null; method: PaymentMethod; note: string | null }): Observable<Receipt> {
    return this.http.post<Receipt>('/api/payments/settle', body);
  }
  receipt(id: number): Observable<Receipt> {
    return this.http.get<Receipt>(`/api/payments/${id}/receipt`);
  }
  voidPayment(id: number, reason: string): Observable<Receipt> {
    return this.http.post<Receipt>(`/api/payments/${id}/void`, { reason });
  }

  // ---- Dashboard / subscription ----
  dashboard(): Observable<Dashboard> {
    return this.http.get<Dashboard>('/api/dashboard');
  }
  due(until: string | null, overdueOnly: boolean): Observable<DueItem[]> {
    return this.http.get<DueItem[]>('/api/dashboard/due', { params: toParams({ until, overdueOnly }) });
  }
  pricing(): Observable<Pricing> {
    return this.http.get<Pricing>('/api/subscription/pricing');
  }
  usage(): Observable<Usage> {
    return this.http.get<Usage>('/api/subscription/usage');
  }
  subscriptionHistory(): Observable<Subscription[]> {
    return this.http.get<Subscription[]>('/api/subscription/history');
  }
  subscriptionQuote(billingCycle: BillingCycle, addOnCodes: string[]): Observable<SubscriptionQuote> {
    return this.http.post<SubscriptionQuote>('/api/subscription/quote', { billingCycle, addOnCodes });
  }
  /** Confirms the shown price with the transfer screenshot (required unless the price is custom). */
  confirmSubscription(billingCycle: BillingCycle, addOnCodes: string[], proof: File | null): Observable<Subscription> {
    const form = new FormData();
    form.append('billingCycle', billingCycle);
    for (const code of addOnCodes) form.append('addOnCodes', code);
    if (proof) form.append('proof', proof);
    return this.http.post<Subscription>('/api/subscription/confirm', form);
  }
  /** Attaches or replaces the transfer screenshot while the subscription waits for activation. */
  uploadPaymentProof(subscriptionId: number, proof: File): Observable<Subscription> {
    const form = new FormData();
    form.append('proof', proof);
    return this.http.put<Subscription>(`/api/subscription/${subscriptionId}/payment-proof`, form);
  }
  paymentProof(subscriptionId: number, admin = false): Observable<Blob> {
    const url = admin ? `/api/admin/subscriptions/${subscriptionId}/payment-proof` : `/api/subscription/${subscriptionId}/payment-proof`;
    return this.http.get(url, { responseType: 'blob' });
  }

  // ---- Reports ----
  profit(query: Query): Observable<ProfitReport> {
    return this.http.get<ProfitReport>('/api/reports/profit', { params: toParams(query) });
  }
  transactions(query: Query): Observable<Paged<TransactionLogItem>> {
    return this.http.get<Paged<TransactionLogItem>>('/api/reports/transactions', { params: toParams(query) });
  }

  // ---- Imports ----
  imports(): Observable<ImportBatch[]> {
    return this.http.get<ImportBatch[]>('/api/imports');
  }
  importBatch(id: number): Observable<ImportBatch> {
    return this.http.get<ImportBatch>(`/api/imports/${id}`);
  }
  uploadImport(type: ImportType, file: File): Observable<ImportBatch> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<ImportBatch>(`/api/imports/${type}`, form);
  }
  commitImport(id: number): Observable<ImportBatch> {
    return this.http.post<ImportBatch>(`/api/imports/${id}/commit`, {});
  }
  rollbackImport(id: number): Observable<ImportBatch> {
    return this.http.post<ImportBatch>(`/api/imports/${id}/rollback`, {});
  }
  importTemplate(type: ImportType): Observable<Blob> {
    return this.http.get(`/api/imports/template/${type}`, { responseType: 'blob' });
  }

  // ---- Users ----
  users(): Observable<TenantUser[]> {
    return this.http.get<TenantUser[]>('/api/users');
  }
  createStaff(body: { fullName: string; email: string; phone: string | null; password: string }): Observable<TenantUser> {
    return this.http.post<TenantUser>('/api/users', body);
  }
  setUserActive(id: string, isActive: boolean): Observable<TenantUser> {
    return this.http.put<TenantUser>(`/api/users/${id}/active`, { isActive });
  }
  resetPassword(id: string, newPassword: string): Observable<void> {
    return this.http.put<void>(`/api/users/${id}/password`, { newPassword });
  }

  // ---- Feedback ----
  myFeedback(): Observable<Feedback[]> {
    return this.http.get<Feedback[]>('/api/feedback');
  }
  sendFeedback(type: string, description: string, image: File | null): Observable<Feedback> {
    const form = new FormData();
    form.append('type', type);
    form.append('description', description);
    if (image) form.append('image', image);
    return this.http.post<Feedback>('/api/feedback', form);
  }
  replyFeedback(id: number, body: string): Observable<Feedback> {
    return this.http.post<Feedback>(`/api/feedback/${id}/replies`, { body });
  }
  feedbackImage(id: number, admin = false): Observable<Blob> {
    return this.http.get(admin ? `/api/admin/feedback/${id}/image` : `/api/feedback/${id}/image`, { responseType: 'blob' });
  }

  // ---- Platform admin ----
  adminOverview(): Observable<AdminOverview> {
    return this.http.get<AdminOverview>('/api/admin/overview');
  }
  adminTenants(search: string | null, filter: AdminTenantFilter | null = null): Observable<AdminTenant[]> {
    return this.http.get<AdminTenant[]>('/api/admin/tenants', { params: toParams({ search, filter }) });
  }
  adminPricing(): Observable<AdminPricing> {
    return this.http.get<AdminPricing>('/api/admin/pricing');
  }
  adminUpdateTier(id: number, body: { nameAr: string; nameEn: string; maxActiveCustomers: number | null }): Observable<AdminPricing> {
    return this.http.put<AdminPricing>(`/api/admin/pricing/tiers/${id}`, body);
  }
  /** Each price change is a new dated row from effectiveFrom (default today, never in the past). */
  adminSetTierPrice(id: number, body: DatedValueRequest): Observable<AdminPricing> {
    return this.http.put<AdminPricing>(`/api/admin/pricing/tiers/${id}/price`, body);
  }
  adminSetAddOnPrice(featureId: number, tierId: number, body: DatedValueRequest): Observable<AdminPricing> {
    return this.http.put<AdminPricing>(`/api/admin/pricing/add-ons/${featureId}/tiers/${tierId}/price`, body);
  }
  adminSetBundleDiscount(addOnCount: number, body: DatedValueRequest): Observable<AdminPricing> {
    return this.http.put<AdminPricing>(`/api/admin/pricing/bundle-discounts/${addOnCount}`, body);
  }
  adminUpdateSetting(key: string, value: string): Observable<AdminPricing> {
    return this.http.put<AdminPricing>(`/api/admin/pricing/settings/${encodeURIComponent(key)}`, { value });
  }
  activateSubscription(id: number, body: { periodStart: string | null; customMonthlyPrice: number | null; notes: string | null }): Observable<Subscription> {
    return this.http.post<Subscription>(`/api/admin/subscriptions/${id}/activate`, body);
  }
  adminFeedback(status: FeedbackStatus | null): Observable<Feedback[]> {
    return this.http.get<Feedback[]>('/api/admin/feedback', { params: toParams({ status }) });
  }
  adminReply(id: number, body: string): Observable<Feedback> {
    return this.http.post<Feedback>(`/api/admin/feedback/${id}/replies`, { body });
  }
  adminSetFeedbackStatus(id: number, status: FeedbackStatus): Observable<Feedback> {
    return this.http.put<Feedback>(`/api/admin/feedback/${id}/status`, { status });
  }
}
