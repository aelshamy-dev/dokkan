# Daftar Qest (دفتر قسط): MVP Scope (locked 2026-11-28)

Multi-tenant SaaS for small Egyptian merchants: sell cash or on installments, track stock, collect installments, see profit.
Scope is locked. Anything new goes to "After MVP" at the bottom.

## Stack
- .NET 10 (LTS) Web API, Clean Architecture (Domain, Application, Infrastructure, API), EF Core, SQL Server / Azure SQL
- Latest stable Angular (standalone components, Angular Material), RTL Arabic UI with English toggle
- ASP.NET Core Identity + JWT, tenant and role in claims; TenantId on every row with EF global query filters
- xUnit tests for every feature, Swagger, docker-compose for SQL Server, Serilog, Hangfire, GitHub Actions
- Starter: Jason Taylor Clean Architecture template

## Standing rules
- `decimal` only for money and rates. Round installments to whole EGP; the difference goes in the last installment.
- Prices, plans, tiers, limits, trial length and discounts live in DB tables, never in code.
- Data is always recorded; feature flags control visibility and enforcement only (e.g. cost is snapshotted on every sale even if the Profit add-on is off).
- Collections and viewing are never blocked, by subscription expiry or tier limits.

## Modules

### Core (always on)
1. **Sign-up & tenant**: merchant creates an account -> new tenant + Owner user. Roles: Owner, Staff (Staff cannot see cost price).
2. **Subscription & pricing transparency**
   - Trial (length in DB, default 14 days, all features on). Then a paid subscription; tier set automatically by active customers (customers with unfinished installments).
   - Tiers: Starter <=100 (199/mo), Growth <=500 (449), Pro <=2,000 (899), Enterprise custom. Add-ons per tier: 99 / 149 / 249. Bundle discount on total: 10% with one add-on, 20% with both. Annual = 10 months. All in EGP, all in DB.
   - Pricing page at sign-up showing tiers, add-ons, discount and the active-customer rule.
   - End of trial: show current active-customer count, resulting tier and total, merchant confirms.
   - Dashboard usage meter ("73 / 100") changing color near the limit; notice at 90%; explicit price confirmation before any tier change.
   - At the limit only adding new customers is blocked. After trial/expiry without payment: new sales blocked, collections and viewing keep working.
   - Activation is manual by platform admin (no payment gateway in MVP).
   - Tables: Features, PlanTiers, PlanPrices, AddOnPrices, BundleDiscounts, TenantSubscription, TenantFeatures.
3. **Products**: name, SKU, category, selling (cash) price, cost price (Owner only), image, active flag.
4. **Customers**: name, national ID, phone, address, optional guarantor.
5. **Installment calculation engine** (pure domain service, decimal only)
   - Inputs: price, down payment (fixed or %), months, interest (none / flat annual % / reducing-balance %), admin fee (none / fixed / %, upfront or spread), early-settlement rebate method.
   - Flat: installment = (financed + financed x rate x years) / months. Reducing: P x r / (1 - (1 + r)^-n), r = annual / 12.
   - Output: financed amount, interest, fees, installment, total, full schedule (principal/interest per row for reducing).
6. **Calculator (estimate)**: same terms form + engine, shows the schedule, saves nothing, printable/shareable as an estimate, converts to a sale in one click.
7. **Sale**: cash or installment; all terms chosen on the sale screen. Saved Plans are optional templates that prefill the form; every field stays editable. Terms, schedule and cost per line are frozen on the contract. Printable contract PDF. Cancel restores stock.
8. **Legacy contracts**: enter an existing contract manually with its original schedule stored as-is (never recalculated, no stock impact, IsLegacy = true); already-paid installments recorded as payments with original dates.
9. **Excel import**: products (+ opening stock), customers, legacy contracts, paid installments; plus a simple one-row-per-contract template. Link by SKU, national ID/phone, contract no. Preview with per-row Arabic errors, then confirm. One transaction per batch, ImportBatchId, rollback if no new payments since. Hangfire for large files, max 10,000 rows. Warn (don't block) when totals don't match.
10. **Payments**: full, partial, early settlement with receipt. Rebate method per contract: proportional (default), Rule of 78, or none. Reducing balance rebates unearned interest.
11. **Dashboard**: due today, overdue, expected collections this month, usage meter.
12. **Complaints & suggestions**: in-app button (type, description, optional image), stored in a table, emails platform admin. Admin screen with status (New / In progress / Resolved) and reply; merchant sees status and replies.

### Add-on: Inventory
- StockMovement table is the source of truth: OpeningBalance, StockIn, Sale, SaleCancel.
- Cached QuantityOnHand updated in the same transaction (rowversion).
- Current stock entered on the product screen or via Excel (both create OpeningBalance).
- Sold vs remaining report per product; low-stock alert (reorder level per product).
- Tenant setting: insufficient stock blocks or only warns.
- When the add-on is off, sales neither deduct nor block.

### Add-on: Profit & Reports
- Gross profit per sale: price minus snapshotted cost, plus interest and admin-fee income. Filter by period and product.
- Two views side by side: profit booked at sale, and profit realized in proportion to amounts collected.
- Detailed transaction log: sales (cash and installment), payments, stock movements; filter by date, product, customer.

## Engine unit tests (must pass)
Price 20,000, 20% down (4,000), 16,000 financed, 12 months:
| Method | Installment | Total interest |
|---|---|---|
| No interest | 1,333 x 11, then 1,337 | 0 |
| Flat 20%/yr | 1,600 | 3,200 |
| Reducing 20%/yr | ~1,482 | ~1,785 |
Admin fee 2% = 320 (upfront, or ~26.67/month spread). Plus a test per early-settlement rebate method.

## Build order
1. Foundation: solution, multi-tenancy, auth, CI, DB schema (approve before module code)
2. Products, Customers, Engine + tests, Calculator
3. Sale, Payments, Legacy contracts, Dashboard
4. Excel import
5. Inventory add-on, Profit & Reports add-on, feature flags
6. Sign-up flow, Subscription & pricing pages, Complaints & suggestions

## After MVP
Payment gateway (Paymob/Fawry), WhatsApp/SMS reminders, late fees, suppliers and purchase invoices, IMEI/serials, stock valuation and slow movers, shop expenses and net P&L, public catalog, multi-branch, full ticketing/chat support.
