using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DubaiJobs.Migrations
{
    /// <inheritdoc />
    public partial class AddJobCategoryIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ReminderSentAt",
                table: "AutoApplyOrders",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResumeOriginalFileName",
                table: "AutoApplyOrders",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ResumePath",
                table: "AutoApplyOrders",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "UpiReference",
                table: "AutoApplyOrders",
                type: "varchar(40)",
                maxLength: 40,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "UpiSubmittedAt",
                table: "AutoApplyOrders",
                type: "datetime(6)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReminderSentAt",
                table: "AutoApplyOrders");

            migrationBuilder.DropColumn(
                name: "ResumeOriginalFileName",
                table: "AutoApplyOrders");

            migrationBuilder.DropColumn(
                name: "ResumePath",
                table: "AutoApplyOrders");

            migrationBuilder.DropColumn(
                name: "UpiReference",
                table: "AutoApplyOrders");

            migrationBuilder.DropColumn(
                name: "UpiSubmittedAt",
                table: "AutoApplyOrders");
        }
    }
}
