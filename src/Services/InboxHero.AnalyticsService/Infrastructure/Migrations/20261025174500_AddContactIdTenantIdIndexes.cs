using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.AnalyticsService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddContactIdTenantIdIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_CampaignRecipients_TenantId_ContactId",
                table: "CampaignRecipients",
                columns: new[] { "TenantId", "ContactId" });

            migrationBuilder.CreateIndex(
                name: "IX_AnalyticsEvents_TenantId_ContactId",
                table: "AnalyticsEvents",
                columns: new[] { "TenantId", "ContactId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CampaignRecipients_TenantId_ContactId",
                table: "CampaignRecipients");

            migrationBuilder.DropIndex(
                name: "IX_AnalyticsEvents_TenantId_ContactId",
                table: "AnalyticsEvents");
        }
    }
}
