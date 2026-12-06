using Dokkan.Application.Calculator;
using Dokkan.Application.Catalog;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Customers;
using Dokkan.Application.Dashboard;
using Dokkan.Application.Features;
using Dokkan.Application.Imports;
using Dokkan.Application.InstallmentPlans;
using Dokkan.Application.Inventory;
using Dokkan.Application.Payments;
using Dokkan.Application.Reports;
using Dokkan.Application.Sales;
using Dokkan.Application.Subscriptions;
using Dokkan.Application.Support;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Dokkan.Application;

public static class DependencyInjection
{
    /// <summary>Registers application services and validators. Add each new module's service here.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<TenantOverride>();
        services.AddScoped<IFeatureService, FeatureService>();

        services.AddScoped<SubscriptionService>();
        services.AddScoped<ISubscriptionService>(sp => sp.GetRequiredService<SubscriptionService>());
        services.AddScoped<ISubscriptionGuard>(sp => sp.GetRequiredService<SubscriptionService>());
        services.AddScoped<ISubscriptionAdminService>(sp => sp.GetRequiredService<SubscriptionService>());
        services.AddScoped<IPricingAdminService, PricingAdminService>();

        services.AddScoped<IStockService, StockService>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<ICalculatorService, CalculatorService>();
        services.AddScoped<IInstallmentPlanService, InstallmentPlanService>();

        services.AddScoped<DocumentNumbers>();
        services.AddScoped<SaleService>();
        services.AddScoped<ISaleService>(sp => sp.GetRequiredService<SaleService>());
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IReportService, ReportService>();

        services.AddScoped<IImportService, ImportService>();
        services.AddScoped<ImportJobs>();
        services.AddScoped<IFeedbackService, FeedbackService>();

        return services;
    }
}
