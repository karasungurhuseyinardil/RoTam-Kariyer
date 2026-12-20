using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RoTam.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeedPricingAndJobSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FeedUrl",
                table: "JobSources",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetKind",
                table: "JobSources",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.InsertData(
                table: "JobSources",
                columns: new[] { "Id", "AllowedHost", "Code", "FeedUrl", "IsEnabled", "LastSyncAt", "LastSyncStatus", "Mode", "Name", "TargetKind" },
                values: new object[,]
                {
                    { new Guid("20000000-0000-0000-0000-000000000001"), "remotive.com", "remotive", "https://remotive.com/api/remote-jobs?limit=50", true, null, null, "AuthorizedApi", "Remotive Uzaktan İlanlar", "Private" },
                    { new Guid("20000000-0000-0000-0000-000000000002"), "www.arbeitnow.com", "arbeitnow", "https://www.arbeitnow.com/api/job-board-api", true, null, null, "AuthorizedApi", "Arbeitnow Teknoloji & Uzaktan İlanlar", "Private" },
                    { new Guid("20000000-0000-0000-0000-000000000003"), "www.resmigazete.gov.tr", "resmi-gazete", null, false, null, null, "AuthorizedApi", "Resmî Gazete Personel Duyuruları (RSS)", "Public" }
                });

            migrationBuilder.InsertData(
                table: "Prices",
                columns: new[] { "Id", "Amount", "Currency", "IsActive", "Period", "PlanId" },
                values: new object[,]
                {
                    { new Guid("30000000-0000-0000-0000-000000000001"), 79m, "TRY", true, "monthly", new Guid("10000000-0000-0000-0000-000000000001") },
                    { new Guid("30000000-0000-0000-0000-000000000002"), 790m, "TRY", true, "yearly", new Guid("10000000-0000-0000-0000-000000000001") },
                    { new Guid("30000000-0000-0000-0000-000000000003"), 99m, "TRY", true, "one_time", new Guid("10000000-0000-0000-0000-000000000001") },
                    { new Guid("30000000-0000-0000-0000-000000000004"), 149m, "TRY", true, "monthly", new Guid("10000000-0000-0000-0000-000000000002") },
                    { new Guid("30000000-0000-0000-0000-000000000005"), 1490m, "TRY", true, "yearly", new Guid("10000000-0000-0000-0000-000000000002") },
                    { new Guid("30000000-0000-0000-0000-000000000006"), 179m, "TRY", true, "one_time", new Guid("10000000-0000-0000-0000-000000000002") },
                    { new Guid("30000000-0000-0000-0000-000000000007"), 249m, "TRY", true, "monthly", new Guid("10000000-0000-0000-0000-000000000003") },
                    { new Guid("30000000-0000-0000-0000-000000000008"), 2490m, "TRY", true, "yearly", new Guid("10000000-0000-0000-0000-000000000003") },
                    { new Guid("30000000-0000-0000-0000-000000000009"), 299m, "TRY", true, "one_time", new Guid("10000000-0000-0000-0000-000000000003") }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000001"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000002"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000003"));

            migrationBuilder.DeleteData(
                table: "Prices",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000001"));

            migrationBuilder.DeleteData(
                table: "Prices",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000002"));

            migrationBuilder.DeleteData(
                table: "Prices",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000003"));

            migrationBuilder.DeleteData(
                table: "Prices",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000004"));

            migrationBuilder.DeleteData(
                table: "Prices",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000005"));

            migrationBuilder.DeleteData(
                table: "Prices",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000006"));

            migrationBuilder.DeleteData(
                table: "Prices",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000007"));

            migrationBuilder.DeleteData(
                table: "Prices",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000008"));

            migrationBuilder.DeleteData(
                table: "Prices",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000009"));

            migrationBuilder.DropColumn(
                name: "FeedUrl",
                table: "JobSources");

            migrationBuilder.DropColumn(
                name: "TargetKind",
                table: "JobSources");
        }
    }
}
