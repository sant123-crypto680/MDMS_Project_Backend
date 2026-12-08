using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MDMS_PRoject_Backend.Migrations
{
    /// <inheritdoc />
    public partial class AddHighConsumptionAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alerts_MeterId",
                table: "Alerts");

            migrationBuilder.AddColumn<double>(
                name: "Consumption",
                table: "Alerts",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerId",
                table: "Alerts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PeriodEnd",
                table: "Alerts",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PeriodStart",
                table: "Alerts",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Threshold",
                table: "Alerts",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_CustomerId",
                table: "Alerts",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "UX_Alerts_MeterId_PeriodStart_PeriodEnd",
                table: "Alerts",
                columns: new[] { "MeterId", "PeriodStart", "PeriodEnd" },
                unique: true,
                filter: "\"MeterId\" IS NOT NULL AND \"PeriodStart\" IS NOT NULL AND \"PeriodEnd\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Alerts_Users_CustomerId",
                table: "Alerts",
                column: "CustomerId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Alerts_Users_CustomerId",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_CustomerId",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "UX_Alerts_MeterId_PeriodStart_PeriodEnd",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Consumption",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "CustomerId",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "PeriodEnd",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "PeriodStart",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Threshold",
                table: "Alerts");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_MeterId",
                table: "Alerts",
                column: "MeterId");
        }
    }
}
