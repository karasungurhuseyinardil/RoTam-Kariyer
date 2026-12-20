using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoTam.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlanNavigationForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Features_Plans_SubscriptionPlanId",
                table: "Features");

            migrationBuilder.DropForeignKey(
                name: "FK_Prices_Plans_SubscriptionPlanId",
                table: "Prices");

            migrationBuilder.DropIndex(
                name: "IX_Prices_SubscriptionPlanId",
                table: "Prices");

            migrationBuilder.DropIndex(
                name: "IX_Features_SubscriptionPlanId",
                table: "Features");

            migrationBuilder.DropColumn(
                name: "SubscriptionPlanId",
                table: "Prices");

            migrationBuilder.DropColumn(
                name: "SubscriptionPlanId",
                table: "Features");

            migrationBuilder.AddForeignKey(
                name: "FK_Features_Plans_PlanId",
                table: "Features",
                column: "PlanId",
                principalTable: "Plans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Prices_Plans_PlanId",
                table: "Prices",
                column: "PlanId",
                principalTable: "Plans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Features_Plans_PlanId",
                table: "Features");

            migrationBuilder.DropForeignKey(
                name: "FK_Prices_Plans_PlanId",
                table: "Prices");

            migrationBuilder.AddColumn<Guid>(
                name: "SubscriptionPlanId",
                table: "Prices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubscriptionPlanId",
                table: "Features",
                type: "uuid",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "career_matching", new Guid("10000000-0000-0000-0000-000000000001") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "cv_analysis", new Guid("10000000-0000-0000-0000-000000000001") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "profile", new Guid("10000000-0000-0000-0000-000000000001") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "ai_chat", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "applications", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "career_matching", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "cv_analysis", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "kpss_eligibility", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "notifications", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "profile", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "roadmap", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "whatsapp", new Guid("10000000-0000-0000-0000-000000000002") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "advanced_filters", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "ai_chat", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "applications", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "career_matching", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "career_report", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "cv_analysis", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "interview", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "kpss_eligibility", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "notifications", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "profile", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "roadmap", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.UpdateData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "whatsapp", new Guid("10000000-0000-0000-0000-000000000003") },
                column: "SubscriptionPlanId",
                value: null);

            migrationBuilder.CreateIndex(
                name: "IX_Prices_SubscriptionPlanId",
                table: "Prices",
                column: "SubscriptionPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_Features_SubscriptionPlanId",
                table: "Features",
                column: "SubscriptionPlanId");

            migrationBuilder.AddForeignKey(
                name: "FK_Features_Plans_SubscriptionPlanId",
                table: "Features",
                column: "SubscriptionPlanId",
                principalTable: "Plans",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Prices_Plans_SubscriptionPlanId",
                table: "Prices",
                column: "SubscriptionPlanId",
                principalTable: "Plans",
                principalColumn: "Id");
        }
    }
}
