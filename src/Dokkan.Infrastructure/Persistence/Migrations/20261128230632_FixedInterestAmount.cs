using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokkan.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FixedInterestAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Terms_FixedInterestAmount",
                table: "Sales",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FixedInterestAmount",
                table: "InstallmentPlans",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Terms_FixedInterestAmount",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "FixedInterestAmount",
                table: "InstallmentPlans");
        }
    }
}
