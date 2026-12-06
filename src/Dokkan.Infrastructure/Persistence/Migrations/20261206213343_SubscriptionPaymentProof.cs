using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokkan.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SubscriptionPaymentProof : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaymentProofPath",
                table: "TenantSubscriptions",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentProofUploadedAt",
                table: "TenantSubscriptions",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaymentProofPath",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "PaymentProofUploadedAt",
                table: "TenantSubscriptions");
        }
    }
}
