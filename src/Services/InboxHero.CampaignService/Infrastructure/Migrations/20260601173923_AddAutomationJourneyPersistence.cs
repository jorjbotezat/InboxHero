using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.CampaignService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAutomationJourneyPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AutomationJourneys",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SegmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Actions = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TriggerSegmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TriggerType = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastModifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Version = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AutomationJourneys", x => new { x.Id, x.TenantId });
                });

            migrationBuilder.CreateTable(
                name: "JourneyInstances",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    JourneyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContactId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContactEmail = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: false),
                    ContactFirstName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ContactLastName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TriggeredBy = table.Column<int>(type: "int", nullable: false),
                    CurrentStep = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastModifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Version = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JourneyInstances", x => new { x.Id, x.TenantId });
                    table.ForeignKey(
                        name: "FK_JourneyInstances_AutomationJourneys_JourneyId_TenantId",
                        columns: x => new { x.JourneyId, x.TenantId },
                        principalTable: "AutomationJourneys",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AutomationJourneys_TenantId",
                table: "AutomationJourneys",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AutomationJourneys_TenantId_CreatedAt",
                table: "AutomationJourneys",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AutomationJourneys_TenantId_Status",
                table: "AutomationJourneys",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_JourneyInstances_JourneyId_ContactId",
                table: "JourneyInstances",
                columns: new[] { "JourneyId", "ContactId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JourneyInstances_JourneyId_TenantId",
                table: "JourneyInstances",
                columns: new[] { "JourneyId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_JourneyInstances_TenantId",
                table: "JourneyInstances",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_JourneyInstances_TenantId_ContactId",
                table: "JourneyInstances",
                columns: new[] { "TenantId", "ContactId" });

            migrationBuilder.CreateIndex(
                name: "IX_JourneyInstances_TenantId_Status",
                table: "JourneyInstances",
                columns: new[] { "TenantId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JourneyInstances");

            migrationBuilder.DropTable(
                name: "AutomationJourneys");
        }
    }
}
