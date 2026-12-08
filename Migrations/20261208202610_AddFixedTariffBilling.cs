using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MDMS_PRoject_Backend.Migrations
{
    /// <inheritdoc />
    public partial class AddFixedTariffBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Bills_MeterId",
                table: "Bills");

            migrationBuilder.AddColumn<DateOnly>(
                name: "PeriodEnd",
                table: "Bills",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PeriodStart",
                table: "Bills",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TariffRate",
                table: "Bills",
                type: "numeric",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "Bills"
                SET "PeriodStart" = to_date("BillingMonth" || '-01', 'YYYY-MM-DD'),
                    "PeriodEnd" = (
                        to_date("BillingMonth" || '-01', 'YYYY-MM-DD')
                        + interval '1 month'
                        - interval '1 day'
                    )::date,
                    "TariffRate" = CASE
                        WHEN "TotalUnits" > 0 THEN "EnergyCharge" / "TotalUnits"::numeric
                        ELSE 0
                    END;
                """);

            migrationBuilder.AlterColumn<DateOnly>(
                name: "PeriodEnd",
                table: "Bills",
                type: "date",
                nullable: false,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateOnly>(
                name: "PeriodStart",
                table: "Bills",
                type: "date",
                nullable: false,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "TariffRate",
                table: "Bills",
                type: "numeric",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Bills_MeterId_PeriodStart_PeriodEnd",
                table: "Bills",
                columns: new[] { "MeterId", "PeriodStart", "PeriodEnd" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Bills_MeterId_PeriodStart_PeriodEnd",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "PeriodEnd",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "PeriodStart",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "TariffRate",
                table: "Bills");

            migrationBuilder.CreateIndex(
                name: "IX_Bills_MeterId",
                table: "Bills",
                column: "MeterId");
        }
    }
}
