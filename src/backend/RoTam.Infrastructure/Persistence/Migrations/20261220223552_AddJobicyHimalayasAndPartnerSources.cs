using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RoTam.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJobicyHimalayasAndPartnerSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "JobSources",
                columns: new[] { "Id", "AllowedHost", "Code", "FeedUrl", "IsEnabled", "LastSyncAt", "LastSyncStatus", "Mode", "Name", "TargetKind" },
                values: new object[,]
                {
                    { new Guid("20000000-0000-0000-0000-000000000004"), "jobicy.com", "jobicy", "https://jobicy.com/api/v2/remote-jobs?count=50", true, null, null, "AuthorizedApi", "Jobicy Uzaktan İlanlar", "Private" },
                    { new Guid("20000000-0000-0000-0000-000000000005"), "himalayas.app", "himalayas", "https://himalayas.app/jobs/api?limit=50", true, null, null, "AuthorizedApi", "Himalayas Teknoloji İlanları", "Private" },
                    { new Guid("20000000-0000-0000-0000-000000000006"), "www.linkedin.com", "linkedin", null, false, null, null, "AuthorizedApi", "LinkedIn İş İlanları (Resmi Partner API)", "Private" },
                    { new Guid("20000000-0000-0000-0000-000000000007"), "www.iskur.gov.tr", "iskur", null, false, null, null, "AuthorizedApi", "İŞKUR İş İlanları (Kurumsal API)", "Private" },
                    { new Guid("20000000-0000-0000-0000-000000000008"), "www.kariyer.net", "kariyer-net", null, false, null, null, "AuthorizedApi", "Kariyer.net (İş Ortağı API)", "Private" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000004"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000005"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000006"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000007"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000008"));
        }
    }
}
