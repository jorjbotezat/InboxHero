using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.AnalyticsService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterializedViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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

            migrationBuilder.Sql("""
                CREATE MATERIALIZED VIEW "mv_campaign_link_summaries" AS
                SELECT
                    "CampaignId",
                    "LinkId",
                    COUNT(*)                AS "TotalClicks",
                    COUNT(DISTINCT "ContactId")  AS "UniqueClicks"
                FROM "AnalyticsEvents"
                WHERE "EventType" = 'LinkClicked' AND "LinkId" IS NOT NULL
                GROUP BY "CampaignId", "LinkId";
                """);

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ON "mv_campaign_link_summaries" ("CampaignId", "LinkId");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP MATERIALIZED VIEW IF EXISTS "mv_campaign_link_summaries";""");
            migrationBuilder.Sql("""DROP MATERIALIZED VIEW IF EXISTS "mv_campaign_summaries";""");
        }
    }
}
