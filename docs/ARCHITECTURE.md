# Daftar Qest (دفتر قسط): Solution Structure (approved 2026-11-28)

> Product name: Daftar Qest / دفتر قسط. The code name `Dokkan` stays in solution, project, namespace, folder and database names until the repo is renamed.

## Repository layout
```
dokkan/
├─ Dokkan.slnx                       # .NET 10 solution (new XML format, VS 2026)
├─ Directory.Build.props             # net10.0, Nullable, TreatWarningsAsErrors, LangVersion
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
│      ├─ Controllers/  thin, one per module; Filters/ (exceptions, [RequireFeature])
│      ├─ Services/     CurrentUser (tenant + user from JWT), Policies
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
| Application layer | Application services per module (`IProductService` + `ProductService`), no MediatR, no AutoMapper | Chosen by Ahmed: most familiar; MediatR/AutoMapper went commercial in 2025 |
| API style | Classic controllers, thin | Familiar; controllers only call application services |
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
| i18n | Transloco, JSON files in `public/i18n`, CDK `[dir]` + `<html dir>` toggle | Arabic (RTL) default, English toggle |
| Config | appsettings.json + appsettings.Development.json + env vars / user-secrets | No secrets in git |

## Local run
See the README.
