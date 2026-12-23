using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoTam.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkableJobSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "JobSources",
                columns: new[] { "Id", "AllowedHost", "Code", "FeedUrl", "IsEnabled", "LastSyncAt", "LastSyncStatus", "Mode", "Name", "TargetKind" },
                values: new object[] { new Guid("20000000-0000-0000-0000-000000000016"), "apply.workable.com", "workable-tr", null, true, null, null, "AuthorizedApi", "Şirket kariyer sayfaları (Workable)", "Private" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000016"));
        }
    }
}
