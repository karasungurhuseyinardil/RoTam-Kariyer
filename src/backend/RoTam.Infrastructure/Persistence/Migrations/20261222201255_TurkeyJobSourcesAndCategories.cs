using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RoTam.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TurkeyJobSourcesAndCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "PublicJobs",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Jobs",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "InTurkey",
                table: "Jobs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.InsertData(
                table: "JobSources",
                columns: new[] { "Id", "AllowedHost", "Code", "FeedUrl", "IsEnabled", "LastSyncAt", "LastSyncStatus", "Mode", "Name", "TargetKind" },
                values: new object[,]
                {
                    { new Guid("20000000-0000-0000-0000-000000000009"), "kamuilan.sbb.gov.tr", "kamu-ilan", null, true, null, null, "AuthorizedApi", "Kamu İlan Portalı", "Public" },
                    { new Guid("20000000-0000-0000-0000-000000000010"), "jobs.smartrecruiters.com", "smartrecruiters-tr", null, true, null, null, "AuthorizedApi", "Şirket kariyer sayfaları (SmartRecruiters)", "Private" },
                    { new Guid("20000000-0000-0000-0000-000000000011"), "jobs.lever.co", "lever-tr", null, true, null, null, "AuthorizedApi", "Şirket kariyer sayfaları (Lever)", "Private" },
                    { new Guid("20000000-0000-0000-0000-000000000012"), "tr.jooble.org", "jooble-tr", null, true, null, null, "AuthorizedApi", "Jooble Türkiye", "Private" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_IsActive_InTurkey_Category",
                table: "Jobs",
                columns: new[] { "IsActive", "InTurkey", "Category" });

            // Kayıtlı ilanların meslek grubu ve ülke bilgisi, kaynaklar açılışta yeniden eşitlenince dolar.
            migrationBuilder.Sql("UPDATE \"JobSources\" SET \"LastSyncAt\" = NULL WHERE \"Mode\" = 'AuthorizedApi';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Jobs_IsActive_InTurkey_Category",
                table: "Jobs");

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000009"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000010"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000011"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000012"));

            migrationBuilder.DropColumn(
                name: "Category",
                table: "PublicJobs");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "InTurkey",
                table: "Jobs");
        }
    }
}
