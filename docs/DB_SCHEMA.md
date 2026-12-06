# Daftar Qest (دفتر قسط): MVP Database Schema (approved 2026-11-28)

> Migration `InitialFoundation` creates sections A and B (platform, identity, tenancy); migration `Modules` creates sections C to F.
>
> Small additions made while building the modules: `Products.ImportBatchId` (so a products import can be rolled back),
> `SaleLines.Description` (item name at sale time; `ProductId` is optional for legacy contracts), `Sales.Notes`,
> `Payments.VoidedAt`, `ImportBatches.FailureMessage`. The transaction log is a query over Sales + Payments + StockMovements
> in `ReportService` rather than a SQL view.

Conventions: every tenant table has `TenantId` (FK Tenants, indexed, global query filter).
Auditable tables also have `CreatedAt, CreatedBy, UpdatedAt, UpdatedBy` (set by interceptor; UTC `datetime2`).
Money `decimal(18,2)`, rates `decimal(9,4)`, quantities `int`. Enums stored as `tinyint`.
Unique indexes are always scoped by `TenantId` (e.g. `UX(TenantId, Sku)`).

## ERD (core)
```mermaid
erDiagram
  Tenants ||--o{ AspNetUsers : has
  Tenants ||--|| TenantSettings : has
  Tenants ||--o{ TenantSubscriptions : has
  Tenants ||--o{ TenantFeatures : has
  Features ||--o{ TenantFeatures : enables
  PlanTiers ||--o{ PlanPrices : priced
  PlanTiers ||--o{ AddOnPrices : priced
  Features ||--o{ AddOnPrices : priced
  PlanTiers ||--o{ TenantSubscriptions : tier
  TenantSubscriptions ||--o{ TenantSubscriptionLines : lines

  Categories ||--o{ Products : groups
  Products ||--o{ StockMovements : moves
  Customers ||--o| Guarantors : guaranteed_by
  Customers ||--o{ Sales : buys
  InstallmentPlans ||--o{ Sales : template_for
  Sales ||--|{ SaleLines : contains
  Products ||--o{ SaleLines : sold_as
  Sales ||--o{ Installments : schedule
  Sales ||--o{ Payments : collected
  Payments ||--o{ PaymentAllocations : split_to
  Installments ||--o{ PaymentAllocations : paid_by
  Sales ||--o{ StockMovements : causes
  ImportBatches ||--o{ ImportRowErrors : errors
  Feedback ||--o{ FeedbackReplies : thread
```

## A. Platform tables (global, no TenantId)
| # | Table | Key columns |
|---|---|---|
| 1 | Tenants | Id, Name, Phone, Email, Status (Trial/Active/Expired/Suspended), CreatedAt |
| 2 | PlatformSettings | Key (PK), Value, Description. Seeds: `TrialDays=14`, `AnnualMonthsCharged=10`, `ImportMaxRows=10000`, `UsageWarningPercent=90`, `AdminEmail` |
| 3 | Features | Id, Code (`Inventory`, `ProfitReports`), NameAr, NameEn, IsAddOn |
| 4 | PlanTiers | Id, Code (Starter/Growth/Pro/Enterprise), NameAr, NameEn, MaxActiveCustomers (null = unlimited), IsCustomPriced, SortOrder |
| 5 | PlanPrices | Id, PlanTierId, MonthlyPrice, EffectiveFrom, EffectiveTo |
| 6 | AddOnPrices | Id, FeatureId, PlanTierId, MonthlyPrice, EffectiveFrom, EffectiveTo |
| 7 | BundleDiscounts | Id, AddOnCount (1, 2), DiscountPercent (10, 20), EffectiveFrom, EffectiveTo |

## B. Identity & tenant setup
| # | Table | Key columns |
|---|---|---|
| 8 | AspNetUsers (+ standard Identity tables) | + TenantId (null for PlatformAdmin), FullName, IsActive |
| 9 | RefreshTokens | Id, UserId, TokenHash, ExpiresAt, CreatedAt, RevokedAt, ReplacedByHash |
| 10 | TenantSettings (1:1) | TenantId (PK), InsufficientStockMode (Block/Warn), DefaultRebateMethod, ContractPrefix, ReceiptPrefix, DefaultLanguage |
| 11 | TenantSequences | TenantId + Name (PK: `Sale`, `Receipt`), NextValue |
| 12 | TenantFeatures | TenantId + FeatureId (PK), IsEnabled, EnabledAt, DisabledAt |
| 13 | TenantSubscriptions | Id, TenantId, PlanTierId, BillingCycle (Monthly/Annual), Status (Trial/PendingActivation/Active/Expired), TrialEndsAt, PeriodStart, PeriodEnd, ActiveCustomersAtQuote, BaseAmount, AddOnsAmount, DiscountPercent, DiscountAmount, TotalAmount, ConfirmedAt, ConfirmedByUserId, ActivatedAt, ActivatedByUserId, Notes, PaymentProofPath (transfer screenshot, required on confirm unless custom-priced), PaymentProofUploadedAt |
| 14 | TenantSubscriptionLines | Id, TenantSubscriptionId, LineType (Tier/AddOn), FeatureId?, Description, MonthlyPrice, Months, Amount (frozen price snapshot) |

## C. Catalog & inventory
| # | Table | Key columns |
|---|---|---|
| 15 | Categories | Id, TenantId, Name, IsDeleted |
| 16 | Products | Id, TenantId, CategoryId?, Sku (UX per tenant), Name, SellingPrice, CostPrice, ImagePath, ReorderLevel, QuantityOnHand (cached), IsActive, IsDeleted, RowVersion |
| 17 | StockMovements | Id (bigint), TenantId, ProductId, Type (OpeningBalance/StockIn/Sale/SaleCancel), Quantity (signed), UnitCost, SaleId?, ImportBatchId?, Note, OccurredAt |

## D. Customers
| # | Table | Key columns |
|---|---|---|
| 18 | Customers | Id, TenantId, FullName, NationalId (UX per tenant, filtered not null), Phone (indexed), Phone2, Address, Notes, ImportBatchId?, IsDeleted |
| 19 | Guarantors | Id, TenantId, CustomerId (UX: one per customer), FullName, NationalId, Phone, Address, Relation |

## E. Sales, schedule, payments
| # | Table | Key columns |
|---|---|---|
| 20 | InstallmentPlans (optional templates) | Id, TenantId, Name, DownPaymentType (Fixed/Percent), DownPaymentValue, Months, InterestMethod (None/Flat/Reducing), AnnualRate, AdminFeeType (None/Fixed/Percent), AdminFeeValue, AdminFeeTiming (Upfront/Spread), RebateMethod (Proportional/RuleOf78/None), IsActive, IsDeleted |
| 21 | Sales (= contract) | Id, TenantId, SaleNo (UX per tenant), SaleType (Cash/Installment), Status (Active/Completed/Settled/Cancelled), CustomerId?, InstallmentPlanId? (reference only), SaleDate, SubTotal, DiscountAmount, TotalPrice, IsLegacy, LegacyContractNo, ImportBatchId?, CancelledAt, CancelReason, RowVersion. **Frozen terms (owned type, same table):** DownPaymentType, DownPaymentValue, DownPaymentAmount, Months, InterestMethod, AnnualRate, InterestAmount, AdminFeeType, AdminFeeValue, AdminFeeTiming, AdminFeeAmount, RebateMethod, FinancedAmount, InstallmentAmount, TotalPayable, FirstDueDate |
| 22 | SaleLines | Id, TenantId, SaleId, ProductId, Quantity, UnitPrice, UnitCost (snapshot, always recorded), LineTotal |
| 23 | Installments | Id, TenantId, SaleId, SeqNo, DueDate, Amount, PrincipalPart, InterestPart, FeePart, PaidAmount, RebateAmount, Status (Pending/Partial/Paid/Settled), PaidAt, RowVersion. UX(SaleId, SeqNo) |
| 24 | Payments (= receipt) | Id (bigint), TenantId, ReceiptNo (UX per tenant), SaleId, CustomerId?, PaymentDate, Amount, PaymentType (DownPayment/CashSale/Installment/EarlySettlement), RebateAmount, Method (Cash/Transfer/Wallet), IsLegacy, ImportBatchId?, IsVoided, VoidReason, Note |
| 25 | PaymentAllocations | Id (bigint), TenantId, PaymentId, InstallmentId, PrincipalAmount, InterestAmount, FeeAmount, RebateAmount (feeds "profit realized" report) |

## F. Import & support
| # | Table | Key columns |
|---|---|---|
| 26 | ImportBatches | Id, TenantId, ImportType (Products/Customers/LegacyContracts/Payments/OneRowContracts), FileName, FilePath, Status (Uploaded/Validated/Committed/RolledBack/Failed), TotalRows, ValidRows, WarningRows, ErrorRows, JobId, CommittedAt, RolledBackAt |
| 27 | ImportRowErrors | Id, TenantId, ImportBatchId, RowNumber, ColumnName, MessageAr, Severity (Error/Warning) |
| 28 | Feedback | Id, TenantId, Type (Complaint/Suggestion), Description, ImagePath, Status (New/InProgress/Resolved), CreatedByUserId |
| 29 | FeedbackReplies | Id, TenantId, FeedbackId, AuthorUserId, IsFromAdmin, Body, CreatedAt |

## No table needed (computed)
| Feature | Source |
|---|---|
| Calculator / estimate | Engine only, saves nothing |
| Transaction log | SQL view `vw_TransactionLog` = Sales + Payments + StockMovements |
| Profit report | SaleLines (price - UnitCost) + Sales terms; realized = PaymentAllocations |
| Dashboard | Installments (due today / overdue / this month) |
| Active customers (tier) | Customers with at least one Sale in Status Active and an unpaid Installment |
| Hangfire, logs | Hangfire's own `HangFire` schema; Serilog to console + rolling file |
