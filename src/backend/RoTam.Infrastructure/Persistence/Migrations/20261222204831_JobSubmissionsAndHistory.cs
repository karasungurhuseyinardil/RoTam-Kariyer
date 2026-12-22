using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RoTam.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class JobSubmissionsAndHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsHidden",
                table: "PublicJobs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ApplyContact",
                table: "Jobs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsHidden",
                table: "Jobs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "JobSubmissions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Company = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Title = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Category = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    EmploymentType = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    WorkModel = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    SalaryRange = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ApplyContact = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SubmitterName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    SubmitterEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobSubmissions", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "JobSources",
                columns: new[] { "Id", "AllowedHost", "Code", "FeedUrl", "IsEnabled", "LastSyncAt", "LastSyncStatus", "Mode", "Name", "TargetKind" },
                values: new object[,]
                {
                    { new Guid("20000000-0000-0000-0000-000000000013"), "job-boards.greenhouse.io", "greenhouse-tr", null, true, null, null, "AuthorizedApi", "Şirket kariyer sayfaları (Greenhouse)", "Private" },
                    { new Guid("20000000-0000-0000-0000-000000000014"), "jobs.ashbyhq.com", "ashby-tr", null, true, null, null, "AuthorizedApi", "Şirket kariyer sayfaları (Ashby)", "Private" },
                    { new Guid("20000000-0000-0000-0000-000000000015"), "rotam-web.onrender.com", "isveren", null, true, null, null, "Manual", "İşverenden doğrudan", "Private" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_JobSubmissions_Status_CreatedAt",
                table: "JobSubmissions",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JobSubmissions");

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000013"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000014"));

            migrationBuilder.DeleteData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000015"));

            migrationBuilder.DropColumn(
                name: "IsHidden",
                table: "PublicJobs");

            migrationBuilder.DropColumn(
                name: "ApplyContact",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "IsHidden",
                table: "Jobs");
        }
    }
}
