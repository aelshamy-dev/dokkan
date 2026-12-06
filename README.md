# Daftar Qest (دفتر قسط)

A record-keeping tool for small Egyptian merchants: it records sales and installments, it never holds customer money or grants credit.

> Product name: **Daftar Qest / دفتر قسط** (formerly the working name "Dokkan"). Code names (`Dokkan.*` projects and namespaces, `web/dokkan-web`, the `Dokkan` database) are unchanged on purpose.

Multi-tenant SaaS for small Egyptian merchants: sell for cash or on installments, track stock, collect installments, see profit.

- Scope: [docs/SCOPE.md](docs/SCOPE.md) (locked)
- Structure and decisions: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)
- Database tables: [docs/DB_SCHEMA.md](docs/DB_SCHEMA.md)

## Run it locally (Windows, VS 2026 or VS Code)

Prerequisites: .NET 10 SDK, Node 22+, SQL Server (local instance or `docker compose up -d`).

**1. Database connection.** The default in `appsettings.json` is
`Server=localhost;Database=Dokkan;Trusted_Connection=True;TrustServerCertificate=True`.
If your instance is named (e.g. SQL Express), override it with user-secrets, never in the file:

```powershell
dotnet user-secrets --project src/Dokkan.Api set "ConnectionStrings:DefaultConnection" "Server=.\SQLEXPRESS;Database=Dokkan;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
```

**2. API.** In Development the API creates/migrates the database on startup and seeds a platform admin
(`admin@dokkan.local` / `Admin12345`, from `appsettings.Development.json`).

```powershell
dotnet run --project src/Dokkan.Api --launch-profile http
```

- API docs (Scalar): http://localhost:5000/scalar
- Health: http://localhost:5000/health
- Hangfire dashboard: http://localhost:5000/hangfire

(The `https` profile also listens on http://localhost:5000, so either works with the web app.)

In VS 2026: open `Dokkan.slnx`, set `Dokkan.Api` as startup project, press F5.

**3. Web.**

```powershell
cd web/dokkan-web
npm install
npm start
```

Open http://localhost:4200, create an account (this creates a tenant + Owner on a trial), and you land on the dashboard.
`/api` calls are proxied to http://localhost:5000 (`proxy.conf.json`), so no CORS setup is needed in development.
HTTPS redirection is off in Development for the same reason.

Platform admin: log in as `admin@dokkan.local` / `Admin12345` to reach `/admin`:
overview of subscriptions and revenue, the shops list (filter by trial / awaiting activation / ending soon / over limit /
expired, activate subscriptions), pricing (tier prices and limits, add-on prices, bundle discounts, platform settings;
every price change is a new dated row, never retroactive) and complaints.

**4. Tests.**

```powershell
dotnet test                       # all .NET tests; integration tests start SQL Server in Docker
# No Docker? Point the integration tests at any SQL Server (a fresh DokkanTests_xxx database is created and dropped):
$env:DOKKAN_TEST_CONNECTION = "Server=.\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True"; dotnet test
cd web/dokkan-web; npx ng test    # Angular unit tests (Vitest)
```

## Configuration

Everything is in `appsettings.json` and can be overridden by environment variables (`Section__Key`) or user-secrets.

| Key | Purpose | Notes |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | SQL Server / Azure SQL | |
| `Jwt:SigningKey` | Token signing key, 32+ chars | Dev key in `appsettings.Development.json`; set a real one per environment |
| `Jwt:AccessTokenMinutes`, `Jwt:RefreshTokenDays` | Token lifetimes | 15 min / 14 days |
| `Database:MigrateOnStartup` | Apply EF migrations at startup | `true` in Development only |
| `Seed:PlatformAdmin:Email/Password` | Creates the platform admin if missing | |
| `Hangfire:Enabled` | Background jobs (Excel import) | Files over 200 KB validate, and batches over 1,000 rows commit, in the background |
| `Smtp:Host`, `Port`, `UserName`, `Password`, `From`, `EnableSsl` | Email to the platform admin on new complaints | Empty host = emails only go to the log. The address is `PlatformSettings.AdminEmail` |
| `FileStorage:LocalRoot` | Local file folder | Azure Blob later behind `IFileStorage` |
| `Cors:AllowedOrigins` | Allowed web origins | Only needed when not using the dev proxy |

Business values (trial days, tier prices, limits, discounts, annual months) are **not** config: they are rows in
`PlatformSettings`, `PlanTiers`, `PlanPrices`, `AddOnPrices`, `BundleDiscounts`.

## How the layers fit (Clean Architecture)

```
Api  ──►  Application  ──►  Domain
 │             ▲
 └──►  Infrastructure ──┘
```

Arrows mean "references". Domain references nothing. `ArchitectureTests` fails the build if this is broken.

| Layer | Project | Put here | Never put here |
|---|---|---|---|
| **Domain** | `src/Dokkan.Domain` | Entities, enums, constants, pure calculations (installment engine, `Money`) | EF, HTTP, Identity, anything with I/O |
| **Application** | `src/Dokkan.Application` | One folder per module: `I<Module>Service`, `<Module>Service`, DTOs, FluentValidation validators. Interfaces for the outside world (`IAppDbContext`, `IClock`, `IFileStorage`, `IEmailSender`, ...) | SQL Server specifics, controllers, Identity classes |
| **Infrastructure** | `src/Dokkan.Infrastructure` | `AppDbContext`, entity configurations, migrations, interceptors, Identity + JWT, file storage, email, Hangfire, Excel/PDF | Business rules |
| **Api** | `src/Dokkan.Api` | Thin controllers, auth policies, `CurrentUser`, exception -> ProblemDetails, `Program.cs` | Business logic or queries |

### Request flow

`Controller` → `I<Module>Service` (Application) → `IAppDbContext` (EF, already filtered to the tenant) → DTO back.
Errors are thrown as `InvalidRequestException` (400), `NotFoundException` (404), `ForbiddenAccessException` (403),
`BusinessRuleException` (409), and turned into ProblemDetails by `GlobalExceptionHandler`.
`FeatureService` + `FeaturesController` is the reference example of this pattern.

### Multi-tenancy (how data never leaks)

1. Every tenant table implements `ITenantOwned` (usually by deriving from `TenantEntity`).
2. `AppDbContext` adds a named global query filter `TenantId == current tenant` to all of them automatically.
   With no tenant (anonymous) the filter returns **nothing**.
3. `TenantStampInterceptor` sets `TenantId` on insert and throws if code writes another tenant's row or changes `TenantId`.
4. The tenant comes from the `tenant_id` claim in the JWT (`CurrentUser`). Platform admins have no tenant and must
   use `IgnoreQueryFilters([AppDbContext.TenantFilter])` explicitly.

### Auth

ASP.NET Core Identity stores users; the API issues a 15-minute JWT (`sub`, `name`, `email`, `tenant_id`, `role`) and a
rotating refresh token (stored hashed; reuse of an old token revokes all of the user's tokens).
Every endpoint requires a signed-in user unless marked `[AllowAnonymous]`. Policies: `TenantMember`, `OwnerOnly`, `PlatformAdmin`.

### Feature flags

`Features` + `TenantFeatures`. Data is always recorded; flags only hide things.
API: `[RequireFeature(FeatureCodes.ProfitReports)]` on read endpoints. Web: `FeatureFlagsService.isEnabled(...)`.
Never put a feature check on collections.

### Adding a module (checklist)

1. Domain: entities in `Entities/<Module>/` deriving from `TenantEntity`; enums.
2. Infrastructure: `IEntityTypeConfiguration` in `Persistence/Configurations/` (max lengths, precision, `TenantId` unique indexes); add the `DbSet` to `AppDbContext` and `IAppDbContext`.
3. Migration: `dotnet ef migrations add <Name> -p src/Dokkan.Infrastructure -s src/Dokkan.Api -o Persistence/Migrations`
4. Application: `<Module>/I<Module>Service.cs`, `<Module>Service.cs`, DTOs, validators; register in `DependencyInjection.cs`.
5. Api: `Controllers/<Module>Controller.cs` with the right policy.
6. Tests: unit tests for rules/calculations, an integration test that proves another tenant can't see the data.
7. Web: `src/app/features/<module>/` standalone pages, route in `app.routes.ts`, strings in `public/i18n/ar.json` + `en.json`.

## Web app layout

```
web/dokkan-web/src/app/
├─ core/       auth (service, interceptor, guards), i18n (LanguageService, Transloco loader), features (flags)
├─ layout/     shell: toolbar, side menu, content
└─ features/   one folder per module (auth, dashboard, ... )
```

Arabic (RTL) is the default; the toolbar button switches to English (LTR) and remembers the choice.

## Modules (MVP)

| Module | API | Web |
|---|---|---|
| Products, categories, images | `/api/products`, `/api/categories`, `/api/files/products/...` (public image URLs) | `/products` |
| Customers + guarantor | `/api/customers` | `/customers`, `/customers/:id` |
| Installment engine | `Dokkan.Domain/Services/InstallmentEngine.cs`, `RebateCalculator.cs`, `PaymentAllocator.cs` | |
| Calculator (estimate) | `POST /api/calculator/quote` | `/calculator` (print estimate, convert to sale) |
| Saved plans (templates) | `/api/installment-plans` | `/settings/plans` |
| Sale / contract / cancel | `/api/sales`, `/api/sales/{id}/cancel` | `/sales/new`, `/sales/:id` |
| Legacy contracts | `POST /api/sales/legacy` | `/sales/legacy` |
| Payments, early settlement, void, receipt | `/api/payments` | collect/settle dialogs, `/payments`, `/collections` |
| Dashboard + usage meter | `/api/dashboard` | `/` |
| Excel import | `/api/imports` | `/imports` |
| Inventory add-on | `/api/inventory` (`[RequireFeature(Inventory)]`) | `/inventory`, `/settings/inventory` |
| Profit & Reports add-on | `/api/reports` (Owner + `[RequireFeature(ProfitReports)]`) | `/reports/profit`, `/reports/transactions` |
| Subscription & pricing | `/api/subscription` (pricing is public), `/api/admin/subscriptions/{id}/activate` | `/pricing`, `/settings/subscription`, `/admin/tenants` |
| Staff users | `/api/users` (Owner) | `/settings/users` |
| Complaints & suggestions | `/api/feedback`, `/api/admin/feedback` | toolbar button, `/feedback`, `/admin/feedback` |

Shared web pieces live in `src/app/shared/` (money/day pipes, terms form, quote view, pickers, payment and confirm dialogs).

Printing (contract, receipt, estimate) opens a print view in a new tab (`/print/...`); the browser's "Save as PDF"
gives the PDF. This keeps Arabic shaping and RTL exact without a server-side PDF library.
