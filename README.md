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
dotnet run --project src/Dokkan.Api --launch-profile https
```

- API docs (Scalar): https://localhost:5001/scalar
- Health: https://localhost:5001/health
- Hangfire dashboard: https://localhost:5001/hangfire

In VS 2026: open `Dokkan.slnx`, set `Dokkan.Api` as startup project, press F5.

**3. Web.**

```powershell
cd web/dokkan-web
npm install
npm start
```

Open http://localhost:4200, create an account (this creates a tenant + Owner on a trial), and you land on the dashboard.
`/api` calls are proxied to https://localhost:5001 (`proxy.conf.json`), so no CORS setup is needed in development.

**4. Tests.**

```powershell
dotnet test                       # all .NET tests; integration tests need Docker Desktop running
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
| `Hangfire:Enabled` | Background jobs (Excel import) | |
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
