using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.AnalyticsService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCampaignRecipients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_CampaignSnapshot",
                table: "CampaignSnapshot");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "CampaignLinks");

            migrationBuilder.DropColumn(
                name: "LastModifiedAt",
                table: "CampaignLinks");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "CampaignLinks");

            migrationBuilder.RenameTable(
                name: "CampaignSnapshot",
                newName: "CampaignSnapshots");

            migrationBuilder.RenameIndex(
                name: "IX_CampaignSnapshot_CampaignId_TemplateId",
                table: "CampaignSnapshots",
                newName: "IX_CampaignSnapshots_CampaignId_TemplateId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_CampaignSnapshots",
                table: "CampaignSnapshots",
                column: "Id");

            migrationBuilder.CreateTable(
                name: "CampaignRecipients",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContactId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContactContent = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampaignRecipients", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CampaignRecipients_CampaignId_ContactId",
                table: "CampaignRecipients",
                columns: new[] { "CampaignId", "ContactId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CampaignRecipients_TenantId_CampaignId",
                table: "CampaignRecipients",
                columns: new[] { "TenantId", "CampaignId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CampaignRecipients");

            migrationBuilder.DropPrimaryKey(
                name: "PK_CampaignSnapshots",
                table: "CampaignSnapshots");

            migrationBuilder.RenameTable(
                name: "CampaignSnapshots",
                newName: "CampaignSnapshot");

            migrationBuilder.RenameIndex(
                name: "IX_CampaignSnapshots_CampaignId_TemplateId",
                table: "CampaignSnapshot",
                newName: "IX_CampaignSnapshot_CampaignId_TemplateId");

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "CampaignLinks",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<DateTime>(
                name: "LastModifiedAt",
                table: "CampaignLinks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "Version",
                table: "CampaignLinks",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddPrimaryKey(
                name: "PK_CampaignSnapshot",
                table: "CampaignSnapshot",
                column: "Id");
        }
    }
}
