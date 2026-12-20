using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoTam.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AiFeatureQuotas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Feature",
                table: "AiUsageLogs",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "career_matching", new Guid("10000000-0000-0000-0000-000000000001") },
                column: "MonthlyQuota",
                value: 10);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "cv_analysis", new Guid("10000000-0000-0000-0000-000000000001") },
                column: "MonthlyQuota",
                value: 3);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "ai_chat", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "MonthlyQuota",
                value: 50);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "career_matching", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "MonthlyQuota",
                value: 50);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "cv_analysis", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "MonthlyQuota",
                value: 30);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "ai_chat", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "MonthlyQuota",
                value: 200);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "career_matching", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "MonthlyQuota",
                value: 200);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "cv_analysis", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "MonthlyQuota",
                value: 100);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Feature",
                table: "AiUsageLogs");

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "career_matching", new Guid("10000000-0000-0000-0000-000000000001") },
                column: "MonthlyQuota",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "cv_analysis", new Guid("10000000-0000-0000-0000-000000000001") },
                column: "MonthlyQuota",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "ai_chat", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "MonthlyQuota",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "career_matching", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "MonthlyQuota",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "cv_analysis", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "MonthlyQuota",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "ai_chat", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "MonthlyQuota",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "career_matching", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "MonthlyQuota",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "cv_analysis", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "MonthlyQuota",
                value: null);
        }
    }
}
