using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DubaiJobs.Migrations
{
    /// <inheritdoc />
    public partial class AddJobIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "EmployerId",
                table: "PostJobs",
                type: "varchar(255)",
                maxLength: 255,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "longtext")
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AlterColumn<string>(
                name: "Category",
                table: "PostJobs",
                type: "varchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "longtext")
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_PostJobs_Category_PostedAt",
                table: "PostJobs",
                columns: new[] { "Category", "PostedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PostJobs_EmployerId",
                table: "PostJobs",
                column: "EmployerId");

            migrationBuilder.CreateIndex(
                name: "IX_PostJobs_PostedAt",
                table: "PostJobs",
                column: "PostedAt");

            migrationBuilder.CreateIndex(
                name: "IX_PostJobs_SalaryMax",
                table: "PostJobs",
                column: "SalaryMax");

            migrationBuilder.CreateIndex(
                name: "IX_PostJobs_SalaryMin",
                table: "PostJobs",
                column: "SalaryMin");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PostJobs_Category_PostedAt",
                table: "PostJobs");

            migrationBuilder.DropIndex(
                name: "IX_PostJobs_EmployerId",
                table: "PostJobs");

            migrationBuilder.DropIndex(
                name: "IX_PostJobs_PostedAt",
                table: "PostJobs");

            migrationBuilder.DropIndex(
                name: "IX_PostJobs_SalaryMax",
                table: "PostJobs");

            migrationBuilder.DropIndex(
                name: "IX_PostJobs_SalaryMin",
                table: "PostJobs");

            migrationBuilder.AlterColumn<string>(
                name: "EmployerId",
                table: "PostJobs",
                type: "longtext",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(255)",
                oldMaxLength: 255)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AlterColumn<string>(
                name: "Category",
                table: "PostJobs",
                type: "longtext",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(100)",
                oldMaxLength: 100)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
        }
    }
}
