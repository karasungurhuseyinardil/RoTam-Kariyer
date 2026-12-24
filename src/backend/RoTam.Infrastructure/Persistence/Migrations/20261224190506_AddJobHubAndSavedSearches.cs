using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RoTam.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJobHubAndSavedSearches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Certifications",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmploymentPreference",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Occupation",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreferredSectors",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HubManaged",
                table: "JobSources",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "CategoryLocked",
                table: "Jobs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "City",
                table: "Jobs",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompanyLogoUrl",
                table: "Jobs",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "Jobs",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "District",
                table: "Jobs",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EducationLevel",
                table: "Jobs",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FirstSeenAt",
                table: "Jobs",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            // Mevcut ilanlar "yeni" sayılmasın ve bildirim üretmesin.
            migrationBuilder.Sql("UPDATE \"Jobs\" SET \"FirstSeenAt\" = \"PublishedAt\";");

            migrationBuilder.AddColumn<Guid>(
                name: "HubJobId",
                table: "Jobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "HubRevision",
                table: "Jobs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "Jobs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsVerified",
                table: "Jobs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "MergedIntoId",
                table: "Jobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Seniority",
                table: "Jobs",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "JobSourceLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceCode = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    SourceName = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobSourceLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JobSourceLinks_Jobs_JobId",
                        column: x => x.JobId,
                        principalTable: "Jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "JobViews",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobViews", x => new { x.UserId, x.Day, x.JobId });
                    table.ForeignKey(
                        name: "FK_JobViews_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SavedSearches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Criteria = table.Column<string>(type: "jsonb", nullable: false),
                    EmailFrequency = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastCheckedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavedSearches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SavedSearches_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SearchStats",
                columns: table => new
                {
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Term = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SearchStats", x => new { x.Day, x.Term });
                });

            migrationBuilder.CreateTable(
                name: "JobAlerts",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedSearchId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EmailedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobAlerts", x => new { x.UserId, x.JobId });
                    table.ForeignKey(
                        name: "FK_JobAlerts_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_JobAlerts_Jobs_JobId",
                        column: x => x.JobId,
                        principalTable: "Jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_JobAlerts_SavedSearches_SavedSearchId",
                        column: x => x.SavedSearchId,
                        principalTable: "SavedSearches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                table: "Features",
                columns: new[] { "Feature", "PlanId", "MonthlyQuota" },
                values: new object[,]
                {
                    { "email_weekly", new Guid("10000000-0000-0000-0000-000000000001"), null },
                    { "job_views", new Guid("10000000-0000-0000-0000-000000000001"), null },
                    { "saved_jobs", new Guid("10000000-0000-0000-0000-000000000001"), null },
                    { "saved_searches", new Guid("10000000-0000-0000-0000-000000000001"), 3 },
                    { "email_daily", new Guid("10000000-0000-0000-0000-000000000002"), null },
                    { "email_weekly", new Guid("10000000-0000-0000-0000-000000000002"), null },
                    { "job_views", new Guid("10000000-0000-0000-0000-000000000002"), null },
                    { "saved_jobs", new Guid("10000000-0000-0000-0000-000000000002"), null },
                    { "saved_searches", new Guid("10000000-0000-0000-0000-000000000002"), 10 },
                    { "email_daily", new Guid("10000000-0000-0000-0000-000000000003"), null },
                    { "email_instant", new Guid("10000000-0000-0000-0000-000000000003"), null },
                    { "email_weekly", new Guid("10000000-0000-0000-0000-000000000003"), null },
                    { "job_views", new Guid("10000000-0000-0000-0000-000000000003"), null },
                    { "saved_jobs", new Guid("10000000-0000-0000-0000-000000000003"), null },
                    { "saved_searches", new Guid("10000000-0000-0000-0000-000000000003"), 50 }
                });

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000001"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000002"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000003"),
                column: "HubManaged",
                value: false);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000004"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000005"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000006"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000007"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000008"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000009"),
                column: "HubManaged",
                value: false);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000010"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000011"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000012"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000013"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000014"),
                column: "HubManaged",
                value: true);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000015"),
                column: "HubManaged",
                value: false);

            migrationBuilder.UpdateData(
                table: "JobSources",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000016"),
                column: "HubManaged",
                value: true);

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_FirstSeenAt",
                table: "Jobs",
                column: "FirstSeenAt");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_HubJobId",
                table: "Jobs",
                column: "HubJobId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_IsActive_PublishedAt",
                table: "Jobs",
                columns: new[] { "IsActive", "PublishedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_MergedIntoId",
                table: "Jobs",
                column: "MergedIntoId");

            migrationBuilder.CreateIndex(
                name: "IX_JobAlerts_EmailedAt_CreatedAt",
                table: "JobAlerts",
                columns: new[] { "EmailedAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_JobAlerts_JobId",
                table: "JobAlerts",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_JobAlerts_SavedSearchId",
                table: "JobAlerts",
                column: "SavedSearchId");

            migrationBuilder.CreateIndex(
                name: "IX_JobSourceLinks_JobId",
                table: "JobSourceLinks",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_JobSourceLinks_SourceCode_IsActive",
                table: "JobSourceLinks",
                columns: new[] { "SourceCode", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_JobViews_Day",
                table: "JobViews",
                column: "Day");

            migrationBuilder.CreateIndex(
                name: "IX_SavedSearches_UserId",
                table: "SavedSearches",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Jobs_Jobs_MergedIntoId",
                table: "Jobs",
                column: "MergedIntoId",
                principalTable: "Jobs",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Jobs_Jobs_MergedIntoId",
                table: "Jobs");

            migrationBuilder.DropTable(
                name: "JobAlerts");

            migrationBuilder.DropTable(
                name: "JobSourceLinks");

            migrationBuilder.DropTable(
                name: "JobViews");

            migrationBuilder.DropTable(
                name: "SearchStats");

            migrationBuilder.DropTable(
                name: "SavedSearches");

            migrationBuilder.DropIndex(
                name: "IX_Jobs_FirstSeenAt",
                table: "Jobs");

            migrationBuilder.DropIndex(
                name: "IX_Jobs_HubJobId",
                table: "Jobs");

            migrationBuilder.DropIndex(
                name: "IX_Jobs_IsActive_PublishedAt",
                table: "Jobs");

            migrationBuilder.DropIndex(
                name: "IX_Jobs_MergedIntoId",
                table: "Jobs");

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "email_weekly", new Guid("10000000-0000-0000-0000-000000000001") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "job_views", new Guid("10000000-0000-0000-0000-000000000001") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "saved_jobs", new Guid("10000000-0000-0000-0000-000000000001") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "saved_searches", new Guid("10000000-0000-0000-0000-000000000001") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "email_daily", new Guid("10000000-0000-0000-0000-000000000002") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "email_weekly", new Guid("10000000-0000-0000-0000-000000000002") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "job_views", new Guid("10000000-0000-0000-0000-000000000002") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "saved_jobs", new Guid("10000000-0000-0000-0000-000000000002") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "saved_searches", new Guid("10000000-0000-0000-0000-000000000002") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "email_daily", new Guid("10000000-0000-0000-0000-000000000003") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "email_instant", new Guid("10000000-0000-0000-0000-000000000003") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "email_weekly", new Guid("10000000-0000-0000-0000-000000000003") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "job_views", new Guid("10000000-0000-0000-0000-000000000003") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "saved_jobs", new Guid("10000000-0000-0000-0000-000000000003") });

            migrationBuilder.DeleteData(
                table: "Features",
                keyColumns: new[] { "Feature", "PlanId" },
                keyValues: new object[] { "saved_searches", new Guid("10000000-0000-0000-0000-000000000003") });

            migrationBuilder.DropColumn(
                name: "Certifications",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "EmploymentPreference",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "Occupation",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "PreferredSectors",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "HubManaged",
                table: "JobSources");

            migrationBuilder.DropColumn(
                name: "CategoryLocked",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "City",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "CompanyLogoUrl",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "District",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "EducationLevel",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "FirstSeenAt",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "HubJobId",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "HubRevision",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "IsVerified",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "MergedIntoId",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "Seniority",
                table: "Jobs");
        }
    }
}
