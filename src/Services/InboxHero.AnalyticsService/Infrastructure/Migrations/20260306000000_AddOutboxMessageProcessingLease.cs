using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.AnalyticsService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOutboxMessageProcessingLease : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ProcessingLeaseExpiresAt",
                table: "OutboxMessages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_Unprocessed_OccurredOn",
                table: "OutboxMessages");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Unprocessed_OccurredOn",
                table: "OutboxMessages",
                column: "OccurredOn",
                filter: "\"Processed\" = false AND (\"ProcessingLeaseExpiresAt\" IS NULL OR \"ProcessingLeaseExpiresAt\" <= now())");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_Unprocessed_OccurredOn",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "ProcessingLeaseExpiresAt",
                table: "OutboxMessages");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Unprocessed_OccurredOn",
                table: "OutboxMessages",
                column: "OccurredOn",
                filter: "\"Processed\" = false");
        }
    }
}
