using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.AnalyticsService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FixCampaignSnapshotUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CampaignSnapshots_CampaignId_TemplateId",
                table: "CampaignSnapshots");

            migrationBuilder.CreateIndex(
                name: "IX_CampaignSnapshots_TenantId_CampaignId",
                table: "CampaignSnapshots",
                columns: new[] { "TenantId", "CampaignId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CampaignSnapshots_TenantId_CampaignId",
                table: "CampaignSnapshots");

            migrationBuilder.CreateIndex(
                name: "IX_CampaignSnapshots_CampaignId_TemplateId",
                table: "CampaignSnapshots",
                columns: new[] { "CampaignId", "TemplateId" },
                unique: true);
        }
    }
}
