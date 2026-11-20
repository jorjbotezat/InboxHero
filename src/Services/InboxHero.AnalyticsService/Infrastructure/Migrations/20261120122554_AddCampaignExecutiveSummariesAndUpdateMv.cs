using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.AnalyticsService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCampaignExecutiveSummariesAndUpdateMv : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CampaignExecutiveSummaries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Verdict = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Headline = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Overview = table.Column<string>(type: "text", nullable: false),
                    HighlightsJson = table.Column<string>(type: "jsonb", nullable: false),
                    LinkTakeawaysJson = table.Column<string>(type: "jsonb", nullable: false),
                    RecommendationsJson = table.Column<string>(type: "jsonb", nullable: false),
                    MetricsSnapshotJson = table.Column<string>(type: "jsonb", nullable: false),
                    ModelId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    FailureReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    GeneratedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampaignExecutiveSummaries", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AnalyticsEvents_CampaignId_LinkId_EventType",
                table: "AnalyticsEvents",
                columns: new[] { "CampaignId", "LinkId", "EventType" });

            migrationBuilder.CreateIndex(
                name: "IX_CampaignExecutiveSummaries_TenantId_CampaignId",
                table: "CampaignExecutiveSummaries",
                columns: new[] { "TenantId", "CampaignId" },
                unique: true);

            migrationBuilder.Sql("""DROP MATERIALIZED VIEW IF EXISTS "mv_campaign_summaries";""");

            migrationBuilder.Sql("""
                CREATE MATERIALIZED VIEW "mv_campaign_summaries" AS
                SELECT
                    "CampaignId",
                    "TenantId",
                    COUNT(*) FILTER (WHERE "EventType" = 'EmailSent')                           AS "EmailsSent",
                    COUNT(*) FILTER (WHERE "EventType" = 'EmailFailed')                         AS "EmailsFailed",
                    COUNT(*) FILTER (WHERE "EventType" = 'EmailOpened')                         AS "EmailsOpened",
                    COUNT(DISTINCT "ContactId") FILTER (WHERE "EventType" = 'EmailOpened')      AS "UniqueOpens",
                    COUNT(*) FILTER (WHERE "EventType" = 'LinkClicked')                         AS "TotalClicks",
                    COUNT(DISTINCT "ContactId") FILTER (WHERE "EventType" = 'LinkClicked')      AS "UniqueClicks"
                FROM "AnalyticsEvents"
                GROUP BY "CampaignId", "TenantId";
                """);

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ON "mv_campaign_summaries" ("CampaignId");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP MATERIALIZED VIEW IF EXISTS "mv_campaign_summaries";""");

            migrationBuilder.Sql("""
                CREATE MATERIALIZED VIEW "mv_campaign_summaries" AS
                SELECT
                    "CampaignId",
                    "TenantId",
                    COUNT(*) FILTER (WHERE "EventType" = 'EmailSent')                           AS "EmailsSent",
                    COUNT(*) FILTER (WHERE "EventType" = 'EmailOpened')                         AS "EmailsOpened",
                    COUNT(DISTINCT "ContactId") FILTER (WHERE "EventType" = 'EmailOpened')      AS "UniqueOpens",
                    COUNT(*) FILTER (WHERE "EventType" = 'LinkClicked')                         AS "TotalClicks",
                    COUNT(DISTINCT "ContactId") FILTER (WHERE "EventType" = 'LinkClicked')      AS "UniqueClicks"
                FROM "AnalyticsEvents"
                GROUP BY "CampaignId", "TenantId";
                """);

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ON "mv_campaign_summaries" ("CampaignId");
                """);

            migrationBuilder.DropTable(
                name: "CampaignExecutiveSummaries");

            migrationBuilder.DropIndex(
                name: "IX_AnalyticsEvents_CampaignId_LinkId_EventType",
                table: "AnalyticsEvents");
        }
    }
}
