# Dokkan: Solution Structure (proposal, pending approval)

## Repository layout
```
dokkan/
├─ Dokkan.slnx                       # .NET 10 solution (new XML format, VS 2026)
├─ Directory.Build.props             # net10.0, Nullable, TreatWarningsAsErrors, LangVersion
├─ Directory.Packages.props          # Central package management (one version per package)
├─ global.json                       # pin .NET 10 SDK
├─ docker-compose.yml                # optional SQL Server 2022 container (local SQL also works)
├─ .github/workflows/ci.yml          # build + test API, build + test Angular
├─ docs/  SCOPE.md, ARCHITECTURE.md, DB_SCHEMA.md
├─ src/
│  ├─ Dokkan.Domain/                 # no dependencies
│  │   ├─ Common/      BaseEntity, AuditableEntity, ITenantOwned, ISoftDelete
│  │   ├─ Entities/    one folder per module (Catalog, Inventory, Customers, Sales, Payments, Subscriptions, Imports, Support)
│  │   ├─ Enums/
│  │   └─ Services/    InstallmentEngine, RebateCalculator (pure, decimal only)
│  ├─ Dokkan.Application/            # depends on Domain
│  │   ├─ Common/Interfaces/  IAppDbContext, ICurrentUser, ITenantContext, IFeatureService,
│  │   │                      IFileStorage, IEmailSender, IClock, ISequenceGenerator
│  │   ├─ Common/Behaviors    validation, Result<T>, paging
│  │   └─ <Module>/           Commands, Queries, DTOs, Validators (FluentValidation)
│  ├─ Dokkan.Infrastructure/         # depends on Application
│  │   ├─ Persistence/  AppDbContext, Configurations/, Migrations/, Interceptors/ (audit, tenant stamping), Seed/
│  │   ├─ Identity/     ApplicationUser, JwtTokenService, RefreshTokens
│  │   ├─ Storage/      LocalFileStorage (Azure Blob later, same interface)
│  │   ├─ Email/        SmtpEmailSender
│  │   ├─ Jobs/         Hangfire setup
│  │   └─ Documents/    Excel (ClosedXML), PDF (QuestPDF)  # added in their modules
│  └─ Dokkan.Api/                    # depends on Application + Infrastructure
│      ├─ Endpoints/ or Controllers/  thin, one per module
│      ├─ Middleware/   exception -> ProblemDetails, tenant resolution from JWT
│      └─ Program.cs    Serilog, OpenAPI + Scalar UI, CORS for Angular, health checks
├─ web/dokkan-web/                   # Angular (latest stable via `ng new`), standalone, Material, RTL
│  └─ src/app/ core/ (auth, interceptors, guards, i18n), shared/, features/<module>/, layout/
└─ tests/
   ├─ Dokkan.Domain.UnitTests/        # engine + rebate tests (the table in SCOPE.md)
   ├─ Dokkan.Application.UnitTests/   # handlers, validators
   └─ Dokkan.Api.IntegrationTests/    # WebApplicationFactory + Testcontainers MsSql: auth, tenant isolation
```

## Key decisions
| Topic | Decision | Why |
|---|---|---|
| Starter | Hand-rolled, same layering as Jason Taylor template | Template pulls Aspire/extra infra; we keep it lean |
| Mediator | No MediatR, no AutoMapper | Both went commercial-licensed in 2025; plain handlers + manual mapping |
| API style | Minimal API endpoint groups per module | Less ceremony, good OpenAPI support in .NET 10 |
| Docs UI | Built-in OpenAPI + Scalar | Swashbuckle no longer default in .NET 9+ |
| Primary keys | `int` identity (`long` for StockMovements, Payments, Allocations) | Simple, fast on SQL Server; tenant filter prevents cross-tenant reads |
| Multi-tenancy | `TenantId` on every tenant row, EF global query filter + SaveChanges interceptor stamps TenantId | One DB, shared schema |
| Platform admin | User with `TenantId = null`, role `PlatformAdmin`; admin endpoints use explicit `IgnoreQueryFilters()` | Only place filters are bypassed |
| Auth | Identity + JWT (15 min) + refresh token (hashed, DB), claims: `sub`, `tenant_id`, `role` | |
| Roles | `Owner`, `Staff`, `PlatformAdmin` | Staff never receives cost fields (DTO level, not just UI) |
| Money | `decimal(18,2)` amounts, `decimal(9,4)` rates | |
| Concurrency | `rowversion` on Products, Sales, Installments | Stock and payment races |
| Numbering | `TenantSequences` table (SaleNo, ReceiptNo) with `UPDLOCK` | Gap-free per tenant |
| Soft delete | Master data only (Products, Customers, Categories, Plans) | Sales are cancelled, payments voided, never deleted |
| i18n | Angular built-in runtime translations (ngx-translate or Transloco), `dir="rtl"` toggle | Arabic default |
| Config | appsettings.json + appsettings.Development.json + env vars / user-secrets | No secrets in git |

## Local run
1. `docker compose up -d` (or use local SQL Server, change connection string)
2. `dotnet ef database update -p src/Dokkan.Infrastructure -s src/Dokkan.Api`
3. `dotnet run --project src/Dokkan.Api`  -> https://localhost:5001/scalar
4. `cd web/dokkan-web && npm i && npm start` -> http://localhost:4200
