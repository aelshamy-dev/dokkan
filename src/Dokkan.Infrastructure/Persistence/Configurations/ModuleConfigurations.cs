using Dokkan.Domain.Entities.Catalog;
using Dokkan.Domain.Entities.Customers;
using Dokkan.Domain.Entities.Imports;
using Dokkan.Domain.Entities.Inventory;
using Dokkan.Domain.Entities.Platform;
using Dokkan.Domain.Entities.Sales;
using Dokkan.Domain.Entities.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokkan.Infrastructure.Persistence.Configurations;

internal static class TenantFk
{
    /// <summary>FK to Tenants with no cascade (tenants are never deleted).</summary>
    public static void HasTenant<T>(this EntityTypeBuilder<T> b) where T : class, Domain.Common.ITenantOwned =>
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
}

// ---- C. Catalog & inventory ----

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.HasTenant();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.TenantId);
    }
}

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.HasTenant();
        b.Property(x => x.Sku).HasMaxLength(50).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.ImagePath).HasMaxLength(300);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.TenantId, x.Sku }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Name });
        b.HasIndex(x => x.ImportBatchId);
        b.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.HasTenant();
        b.Property(x => x.Note).HasMaxLength(300);
        b.HasIndex(x => new { x.TenantId, x.ProductId, x.OccurredAt });
        b.HasIndex(x => x.SaleId);
        b.HasIndex(x => x.ImportBatchId);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Sale>().WithMany().HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Restrict);
    }
}

// ---- D. Customers ----

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.HasTenant();
        b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.NationalId).HasMaxLength(14);
        b.Property(x => x.Phone).HasMaxLength(20).IsRequired();
        b.Property(x => x.Phone2).HasMaxLength(20);
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasIndex(x => new { x.TenantId, x.NationalId }).IsUnique().HasFilter("[NationalId] IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.Phone });
        b.HasIndex(x => new { x.TenantId, x.FullName });
        b.HasIndex(x => x.ImportBatchId);
        b.HasOne(x => x.Guarantor).WithOne().HasForeignKey<Guarantor>(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GuarantorConfiguration : IEntityTypeConfiguration<Guarantor>
{
    public void Configure(EntityTypeBuilder<Guarantor> b)
    {
        b.HasTenant();
        b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.NationalId).HasMaxLength(14);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.Relation).HasMaxLength(50);
        b.HasIndex(x => x.CustomerId).IsUnique();
    }
}

// ---- E. Sales, schedule, payments ----

public sealed class InstallmentPlanConfiguration : IEntityTypeConfiguration<InstallmentPlan>
{
    public void Configure(EntityTypeBuilder<InstallmentPlan> b)
    {
        b.HasTenant();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.DownPaymentValue).HasPrecision(18, 2);
        b.Property(x => x.AnnualRate).HasPrecision(9, 4);
        b.Property(x => x.FixedInterestAmount).HasPrecision(18, 2);
        b.Property(x => x.AdminFeeValue).HasPrecision(18, 2);
        b.HasIndex(x => x.TenantId);
    }
}

public sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> b)
    {
        b.HasTenant();
        b.Property(x => x.SaleNo).HasMaxLength(30).IsRequired();
        b.Property(x => x.LegacyContractNo).HasMaxLength(50);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.CancelReason).HasMaxLength(500);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.TenantId, x.SaleNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasIndex(x => new { x.TenantId, x.SaleDate });
        b.HasIndex(x => new { x.TenantId, x.LegacyContractNo }).HasFilter("[LegacyContractNo] IS NOT NULL");
        b.HasIndex(x => x.ImportBatchId);
        b.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InstallmentPlan>().WithMany().HasForeignKey(x => x.InstallmentPlanId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Installments).WithOne(x => x.Sale).HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Payments).WithOne(x => x.Sale).HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Restrict);

        // Frozen terms live in the Sales table (columns prefixed "Terms_").
        b.OwnsOne(x => x.Terms, t =>
        {
            t.Property(p => p.DownPaymentValue).HasPrecision(18, 2);
            t.Property(p => p.AnnualRate).HasPrecision(9, 4);
            t.Property(p => p.FixedInterestAmount).HasPrecision(18, 2);
            t.Property(p => p.AdminFeeValue).HasPrecision(18, 2);
            t.Property(p => p.DownPaymentAmount).HasPrecision(18, 2);
            t.Property(p => p.InterestAmount).HasPrecision(18, 2);
            t.Property(p => p.AdminFeeAmount).HasPrecision(18, 2);
            t.Property(p => p.FinancedAmount).HasPrecision(18, 2);
            t.Property(p => p.InstallmentAmount).HasPrecision(18, 2);
            t.Property(p => p.TotalPayable).HasPrecision(18, 2);
        });
    }
}

public sealed class SaleLineConfiguration : IEntityTypeConfiguration<SaleLine>
{
    public void Configure(EntityTypeBuilder<SaleLine> b)
    {
        b.HasTenant();
        b.Property(x => x.Description).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.ProductId });
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class InstallmentConfiguration : IEntityTypeConfiguration<Installment>
{
    public void Configure(EntityTypeBuilder<Installment> b)
    {
        b.HasTenant();
        b.Ignore(x => x.Remaining);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.SaleId, x.SeqNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.DueDate, x.Status });
    }
}

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.HasTenant();
        b.Property(x => x.ReceiptNo).HasMaxLength(30).IsRequired();
        b.Property(x => x.VoidReason).HasMaxLength(500);
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasIndex(x => new { x.TenantId, x.ReceiptNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.PaymentDate });
        b.HasIndex(x => x.ImportBatchId);
        b.HasMany(x => x.Allocations).WithOne().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> b)
    {
        b.HasTenant();
        b.HasIndex(x => x.InstallmentId);
        b.HasOne(x => x.Installment).WithMany().HasForeignKey(x => x.InstallmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

// ---- F. Import & support ----

public sealed class ImportBatchConfiguration : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> b)
    {
        b.HasTenant();
        b.Property(x => x.FileName).HasMaxLength(260).IsRequired();
        b.Property(x => x.FilePath).HasMaxLength(300).IsRequired();
        b.Property(x => x.JobId).HasMaxLength(100);
        b.Property(x => x.FailureMessage).HasMaxLength(2000);
        b.HasIndex(x => new { x.TenantId, x.CreatedAt });
        b.HasMany(x => x.Errors).WithOne().HasForeignKey(x => x.ImportBatchId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ImportRowErrorConfiguration : IEntityTypeConfiguration<ImportRowError>
{
    public void Configure(EntityTypeBuilder<ImportRowError> b)
    {
        b.HasTenant();
        b.Property(x => x.ColumnName).HasMaxLength(100);
        b.Property(x => x.MessageAr).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.ImportBatchId, x.RowNumber });
    }
}

public sealed class FeedbackConfiguration : IEntityTypeConfiguration<Feedback>
{
    public void Configure(EntityTypeBuilder<Feedback> b)
    {
        b.HasTenant();
        b.Property(x => x.Description).HasMaxLength(4000).IsRequired();
        b.Property(x => x.ImagePath).HasMaxLength(300);
        b.Property(x => x.CreatedByUserId).HasMaxLength(450).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasIndex(x => x.Status);
        b.HasMany(x => x.Replies).WithOne().HasForeignKey(x => x.FeedbackId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class FeedbackReplyConfiguration : IEntityTypeConfiguration<FeedbackReply>
{
    public void Configure(EntityTypeBuilder<FeedbackReply> b)
    {
        b.HasTenant();
        b.Property(x => x.AuthorUserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.Body).HasMaxLength(4000).IsRequired();
        b.HasIndex(x => x.FeedbackId);
    }
}
