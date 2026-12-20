using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoTam.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class JobDiscoveryAndKpss : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "JobSources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    AllowedHost = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                    Mode = table.Column<string>(type: "text", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    LastSyncAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastSyncStatus = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobSources", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "KpssProfiles",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EducationLevel = table.Column<string>(type: "text", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true),
                    QualificationCodes = table.Column<string[]>(type: "text[]", nullable: false),
                    QualificationCodesComplete = table.Column<bool>(type: "boolean", nullable: false),
                    PreferredCities = table.Column<string[]>(type: "text[]", nullable: false),
                    PreferredInstitutions = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KpssProfiles", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_KpssProfiles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Company = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Location = table.Column<string>(type: "text", nullable: false),
                    SalaryRange = table.Column<string>(type: "text", nullable: true),
                    EmploymentType = table.Column<string>(type: "text", nullable: false),
                    WorkModel = table.Column<string>(type: "text", nullable: false),
                    ExperienceLevel = table.Column<string>(type: "text", nullable: true),
                    RequiredSkills = table.Column<string[]>(type: "text[]", nullable: false),
                    PreferredSkills = table.Column<string[]>(type: "text[]", nullable: false),
                    OriginalUrl = table.Column<string>(type: "text", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ApplicationDeadline = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastVerifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Jobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Jobs_JobSources_SourceId",
                        column: x => x.SourceId,
                        principalTable: "JobSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PublicJobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Institution = table.Column<string>(type: "text", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Quota = table.Column<int>(type: "integer", nullable: true),
                    City = table.Column<string>(type: "text", nullable: false),
                    District = table.Column<string>(type: "text", nullable: true),
                    EducationLevel = table.Column<string>(type: "text", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true),
                    ScoreType = table.Column<string>(type: "text", nullable: true),
                    ExamYear = table.Column<int>(type: "integer", nullable: true),
                    MinimumScore = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    HistoricalBaseScore = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    QualificationCodes = table.Column<string[]>(type: "text[]", nullable: false),
                    SpecialConditions = table.Column<string[]>(type: "text[]", nullable: false),
                    RequirementsVerified = table.Column<bool>(type: "boolean", nullable: false),
                    StartDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ApplicationDeadline = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    OriginalUrl = table.Column<string>(type: "text", nullable: false),
                    LastVerifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PublicJobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PublicJobs_JobSources_SourceId",
                        column: x => x.SourceId,
                        principalTable: "JobSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "KpssScores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScoreType = table.Column<string>(type: "text", nullable: false),
                    ExamYear = table.Column<int>(type: "integer", nullable: false),
                    Score = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KpssScores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_KpssScores_KpssProfiles_UserId",
                        column: x => x.UserId,
                        principalTable: "KpssProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_IsActive_ApplicationDeadline",
                table: "Jobs",
                columns: new[] { "IsActive", "ApplicationDeadline" });

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_SourceId_ExternalId",
                table: "Jobs",
                columns: new[] { "SourceId", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobSources_Code",
                table: "JobSources",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_KpssScores_UserId_ScoreType_ExamYear",
                table: "KpssScores",
                columns: new[] { "UserId", "ScoreType", "ExamYear" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PublicJobs_IsActive_ApplicationDeadline",
                table: "PublicJobs",
                columns: new[] { "IsActive", "ApplicationDeadline" });

            migrationBuilder.CreateIndex(
                name: "IX_PublicJobs_SourceId_ExternalId",
                table: "PublicJobs",
                columns: new[] { "SourceId", "ExternalId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Jobs");

            migrationBuilder.DropTable(
                name: "KpssScores");

            migrationBuilder.DropTable(
                name: "PublicJobs");

            migrationBuilder.DropTable(
                name: "KpssProfiles");

            migrationBuilder.DropTable(
                name: "JobSources");
        }
    }
}
