/** Mirrors the API DTOs (Dokkan.Application). Enums are sent as strings. Dates (DateOnly) are 'yyyy-MM-dd'. */

export type DownPaymentType = 'Fixed' | 'Percent';
export type InterestMethod = 'None' | 'Flat' | 'Reducing' | 'FixedAmount';
export type AdminFeeType = 'None' | 'Fixed' | 'Percent';
export type AdminFeeTiming = 'Upfront' | 'Spread';
export type RebateMethod = 'Proportional' | 'RuleOf78' | 'None';
export type SaleType = 'Cash' | 'Installment';
export type SaleStatus = 'Active' | 'Completed' | 'Settled' | 'Cancelled';
export type InstallmentStatus = 'Pending' | 'Partial' | 'Paid' | 'Settled';
export type PaymentType = 'DownPayment' | 'CashSale' | 'Installment' | 'EarlySettlement';
export type PaymentMethod = 'Cash' | 'Transfer' | 'Wallet';
export type StockMovementType = 'OpeningBalance' | 'StockIn' | 'Sale' | 'SaleCancel';
export type InsufficientStockMode = 'Block' | 'Warn';
export type ImportType = 'Products' | 'Customers' | 'LegacyContracts' | 'Payments' | 'OneRowContracts';
export type ImportStatus = 'Uploaded' | 'Validating' | 'Validated' | 'Committing' | 'Committed' | 'RolledBack' | 'Failed';
export type ImportSeverity = 'Error' | 'Warning';
export type FeedbackType = 'Complaint' | 'Suggestion';
export type FeedbackStatus = 'New' | 'InProgress' | 'Resolved';
export type BillingCycle = 'Monthly' | 'Annual';
export type SubscriptionStatus = 'Trial' | 'PendingActivation' | 'Active' | 'Expired';
export type SubscriptionLineType = 'Tier' | 'AddOn';
export type UsageLevel = 'Ok' | 'Warning' | 'Full';
export type TenantStatus = 'Trial' | 'Active' | 'Expired' | 'Suspended';
export type TransactionKind = 'Sale' | 'Payment' | 'Stock';

export interface Paged<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

// ---- Catalog ----
export interface Category {
  id: number;
  name: string;
}

export interface Product {
  id: number;
  sku: string;
  name: string;
  categoryId: number | null;
  categoryName: string | null;
  sellingPrice: number;
  costPrice: number | null;
  imageUrl: string | null;
  reorderLevel: number;
  quantityOnHand: number;
  isActive: boolean;
}

export interface SaveProduct {
  sku: string;
  name: string;
  categoryId: number | null;
  sellingPrice: number;
  costPrice: number | null;
  reorderLevel: number;
  isActive: boolean;
  openingQuantity: number | null;
}

// ---- Customers ----
export interface Guarantor {
  fullName: string;
  nationalId: string | null;
  phone: string | null;
  address: string | null;
  relation: string | null;
}

export interface CustomerListItem {
  id: number;
  fullName: string;
  nationalId: string | null;
  phone: string;
  address: string | null;
  activeContracts: number;
  outstanding: number;
}

export interface Customer {
  id: number;
  fullName: string;
  nationalId: string | null;
  phone: string;
  phone2: string | null;
  address: string | null;
  notes: string | null;
  guarantor: Guarantor | null;
}

export type SaveCustomer = Omit<Customer, 'id'>;

// ---- Terms / calculator ----
export interface Terms {
  downPaymentType: DownPaymentType;
  downPaymentValue: number;
  months: number;
  interestMethod: InterestMethod;
  annualRate: number;
  adminFeeType: AdminFeeType;
  adminFeeValue: number;
  adminFeeTiming: AdminFeeTiming;
  rebateMethod: RebateMethod;
  firstDueDate: string | null;
  /** Total interest in EGP when interestMethod is FixedAmount. */
  fixedInterestAmount: number;
}

export interface ScheduleRow {
  seqNo: number;
  dueDate: string;
  amount: number;
  principalPart: number;
  interestPart: number;
  feePart: number;
}

export interface Quote {
  price: number;
  downPaymentAmount: number;
  financedAmount: number;
  interestAmount: number;
  adminFeeAmount: number;
  upfrontFeeAmount: number;
  dueAtSigning: number;
  installmentAmount: number;
  lastInstallmentAmount: number;
  totalPayable: number;
  schedule: ScheduleRow[];
}

export interface InstallmentPlan {
  id: number;
  name: string;
  isActive: boolean;
  terms: Terms;
}

// ---- Sales ----
export interface SaleLineRequest {
  productId: number;
  quantity: number;
  unitPrice: number | null;
}

export interface CreateSale {
  saleType: SaleType;
  customerId: number | null;
  saleDate: string | null;
  lines: SaleLineRequest[];
  discountAmount: number;
  installmentPlanId: number | null;
  terms: Terms | null;
  paymentMethod: PaymentMethod;
  notes: string | null;
}

export interface SaleLine {
  id: number;
  productId: number | null;
  description: string;
  quantity: number;
  unitPrice: number;
  unitCost: number | null;
  lineTotal: number;
}

export interface Installment {
  id: number;
  seqNo: number;
  dueDate: string;
  amount: number;
  principalPart: number;
  interestPart: number;
  feePart: number;
  paidAmount: number;
  rebateAmount: number;
  remaining: number;
  status: InstallmentStatus;
  paidAt: string | null;
  isOverdue: boolean;
}

export interface PaymentSummary {
  id: number;
  receiptNo: string;
  paymentDate: string;
  amount: number;
  rebateAmount: number;
  paymentType: PaymentType;
  method: PaymentMethod;
  isVoided: boolean;
  voidReason: string | null;
  isLegacy: boolean;
}

export interface SaleTerms {
  downPaymentType: DownPaymentType;
  downPaymentValue: number;
  downPaymentAmount: number;
  months: number;
  interestMethod: InterestMethod;
  annualRate: number;
  interestAmount: number;
  adminFeeType: AdminFeeType;
  adminFeeValue: number;
  adminFeeTiming: AdminFeeTiming;
  adminFeeAmount: number;
  rebateMethod: RebateMethod;
  financedAmount: number;
  installmentAmount: number;
  totalPayable: number;
  firstDueDate: string;
  fixedInterestAmount: number;
}

export interface Sale {
  id: number;
  saleNo: string;
  saleType: SaleType;
  status: SaleStatus;
  saleDate: string;
  customer: { id: number; fullName: string; phone: string; nationalId: string | null; address: string | null } | null;
  subTotal: number;
  discountAmount: number;
  totalPrice: number;
  terms: SaleTerms | null;
  isLegacy: boolean;
  legacyContractNo: string | null;
  notes: string | null;
  cancelledAt: string | null;
  cancelReason: string | null;
  paidTotal: number;
  outstanding: number;
  lines: SaleLine[];
  installments: Installment[];
  payments: PaymentSummary[];
}

export interface SaleListItem {
  id: number;
  saleNo: string;
  saleType: SaleType;
  status: SaleStatus;
  saleDate: string;
  customerId: number | null;
  customerName: string | null;
  totalPrice: number;
  totalPayable: number;
  outstanding: number;
  isLegacy: boolean;
}

export interface CreateSaleResult {
  sale: Sale;
  warnings: string[];
  receiptId: number | null;
}

export interface CreateLegacyContract {
  customerId: number;
  legacyContractNo: string;
  saleDate: string;
  itemDescription: string;
  productId: number | null;
  totalPrice: number;
  downPayment: number;
  schedule: { dueDate: string; amount: number }[];
  payments: { paymentDate: string; amount: number }[];
  notes: string | null;
}

// ---- Payments ----
export interface Receipt {
  id: number;
  receiptNo: string;
  paymentDate: string;
  amount: number;
  rebateAmount: number;
  paymentType: PaymentType;
  method: PaymentMethod;
  isVoided: boolean;
  voidReason: string | null;
  note: string | null;
  tenantName: string;
  saleId: number;
  saleNo: string;
  customerName: string | null;
  customerPhone: string | null;
  outstandingAfter: number;
  allocations: { seqNo: number; dueDate: string; paid: number; rebate: number }[];
}

export interface PaymentListItem {
  id: number;
  receiptNo: string;
  paymentDate: string;
  amount: number;
  rebateAmount: number;
  paymentType: PaymentType;
  method: PaymentMethod;
  isVoided: boolean;
  saleId: number;
  saleNo: string;
  customerName: string | null;
}

export interface SettlementQuote {
  saleId: number;
  settlementDate: string;
  outstanding: number;
  rebate: number;
  amountDue: number;
  remainingInstallments: number;
  rebateMethod: RebateMethod;
}

// ---- Dashboard / subscription ----
export interface DueItem {
  installmentId: number;
  saleId: number;
  saleNo: string;
  seqNo: number;
  dueDate: string;
  remaining: number;
  customerId: number | null;
  customerName: string | null;
  customerPhone: string | null;
  daysLate: number;
}

export interface Usage {
  activeCustomers: number;
  maxActiveCustomers: number | null;
  percent: number;
  warningPercent: number;
  level: UsageLevel;
  tierCode: string;
  tierNameAr: string;
  tierNameEn: string;
  status: SubscriptionStatus;
  isTrial: boolean;
  trialEndsAt: string | null;
  periodEnd: string | null;
  canSell: boolean;
  canAddCustomers: boolean;
  hasPendingConfirmation: boolean;
  suggestedTierCode: string | null;
}

export interface Dashboard {
  today: string;
  dueTodayCount: number;
  dueTodayAmount: number;
  overdueCount: number;
  overdueAmount: number;
  overdueCustomers: number;
  expectedThisMonth: number;
  collectedThisMonth: number;
  collectedToday: number;
  salesThisMonth: number;
  usage: Usage;
  dueToday: DueItem[];
  overdue: DueItem[];
}

export interface TierPricing {
  code: string;
  nameAr: string;
  nameEn: string;
  maxActiveCustomers: number | null;
  isCustomPriced: boolean;
  monthlyPrice: number | null;
  addOns: { featureCode: string; nameAr: string; nameEn: string; monthlyPrice: number }[];
}

export interface Pricing {
  tiers: TierPricing[];
  bundleDiscounts: { addOnCount: number; discountPercent: number }[];
  trialDays: number;
  annualMonthsCharged: number;
}

export interface QuoteLine {
  lineType: SubscriptionLineType;
  featureCode: string | null;
  description: string;
  monthlyPrice: number;
  months: number;
  amount: number;
}

export interface SubscriptionQuote {
  activeCustomers: number;
  tierCode: string;
  tierNameAr: string;
  tierNameEn: string;
  maxActiveCustomers: number | null;
  isCustomPriced: boolean;
  billingCycle: BillingCycle;
  monthsCovered: number;
  baseAmount: number;
  addOnsAmount: number;
  discountPercent: number;
  discountAmount: number;
  totalAmount: number;
  lines: QuoteLine[];
}

export interface Subscription {
  id: number;
  status: SubscriptionStatus;
  tierCode: string;
  tierNameAr: string;
  tierNameEn: string;
  billingCycle: BillingCycle;
  trialEndsAt: string | null;
  periodStart: string | null;
  periodEnd: string | null;
  totalAmount: number;
  confirmedAt: string | null;
  activatedAt: string | null;
  lines: QuoteLine[];
  /** A transfer screenshot is attached. */
  hasPaymentProof: boolean;
  paymentProofUploadedAt: string | null;
}

export interface AdminTenant {
  tenantId: number;
  name: string;
  email: string | null;
  phone: string | null;
  tenantStatus: TenantStatus;
  createdAt: string;
  activeCustomers: number;
  current: Subscription | null;
  pending: Subscription | null;
  state: AdminTenantState;
  /** Last day of the trial or paid period in force. */
  endsOn: string | null;
  maxActiveCustomers: number | null;
  overLimit: boolean;
  endingSoon: boolean;
}

export type AdminTenantState = 'Trial' | 'TrialEnded' | 'Active' | 'Expired' | 'Suspended' | 'NoSubscription';
export type AdminTenantFilter = 'Trial' | 'TrialEnded' | 'Active' | 'Expired' | 'Suspended' | 'PendingActivation' | 'EndingSoon' | 'OverLimit';

export interface RevenueMonth {
  year: number;
  month: number;
  activations: number;
  amount: number;
}

export interface AdminOverview {
  today: string;
  soonDays: number;
  tenants: number;
  trial: number;
  trialEnded: number;
  active: number;
  expired: number;
  suspended: number;
  pendingActivation: number;
  endingSoon: number;
  overLimit: number;
  monthlyRecurringRevenue: number;
  pendingAmount: number;
  activatedThisMonth: number;
  revenue: RevenueMonth[];
}

export interface DatedValue {
  id: number;
  value: number;
  effectiveFrom: string;
  effectiveTo: string | null;
}

/** What applies today, what is scheduled next, and every row (newest first). */
export interface PriceTimeline {
  current: number | null;
  scheduled: DatedValue | null;
  history: DatedValue[];
}

export interface AdminTier {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  maxActiveCustomers: number | null;
  isCustomPriced: boolean;
  sortOrder: number;
  price: PriceTimeline;
}

export interface AdminFeature {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
}

export interface AdminPricing {
  today: string;
  tiers: AdminTier[];
  addOns: AdminFeature[];
  addOnPrices: { featureId: number; tierId: number; price: PriceTimeline }[];
  bundleDiscounts: { addOnCount: number; percent: PriceTimeline }[];
  settings: { key: string; value: string; description: string | null }[];
}

// ---- Inventory / reports ----
export interface StockMovement {
  id: number;
  occurredAt: string;
  type: StockMovementType;
  quantity: number;
  unitCost: number | null;
  saleId: number | null;
  saleNo: string | null;
  note: string | null;
}

export interface StockReportRow {
  productId: number;
  sku: string;
  name: string;
  categoryName: string | null;
  opening: number;
  stockIn: number;
  sold: number;
  returned: number;
  onHand: number;
  reorderLevel: number;
  isLow: boolean;
}

export interface ProfitReport {
  from: string;
  to: string;
  summary: {
    revenue: number;
    cost: number;
    goodsProfit: number;
    interestIncome: number;
    feeIncome: number;
    bookedProfit: number;
    collected: number;
    realizedProfit: number;
  };
  byProduct: {
    productId: number | null;
    name: string;
    quantity: number;
    revenue: number;
    cost: number;
    goodsProfit: number;
    interestAndFees: number;
    bookedProfit: number;
    realizedProfit: number;
  }[];
  bySale: {
    saleId: number;
    saleNo: string;
    saleDate: string;
    saleType: SaleType;
    customerName: string | null;
    revenue: number;
    cost: number;
    interestAndFees: number;
    bookedProfit: number;
  }[];
}

export interface TransactionLogItem {
  kind: TransactionKind;
  occurredAt: string;
  date: string;
  reference: string;
  description: string;
  amount: number | null;
  quantity: number | null;
  saleId: number | null;
  customerId: number | null;
  customerName: string | null;
  productId: number | null;
  productName: string | null;
  isCancelled: boolean;
}

// ---- Imports / users / feedback ----
export interface ImportBatch {
  id: number;
  importType: ImportType;
  fileName: string;
  status: ImportStatus;
  totalRows: number;
  validRows: number;
  warningRows: number;
  errorRows: number;
  failureMessage: string | null;
  createdAt: string;
  committedAt: string | null;
  rolledBackAt: string | null;
  canCommit: boolean;
  canRollback: boolean;
  errors: { rowNumber: number; columnName: string | null; messageAr: string; severity: ImportSeverity }[];
}

export interface TenantUser {
  id: string;
  fullName: string;
  email: string;
  phone: string | null;
  role: string;
  isActive: boolean;
  createdAt: string;
}

export interface Feedback {
  id: number;
  tenantId: number;
  tenantName: string | null;
  type: FeedbackType;
  description: string;
  hasImage: boolean;
  status: FeedbackStatus;
  createdAt: string;
  replies: { id: number; isFromAdmin: boolean; body: string; createdAt: string }[];
}
