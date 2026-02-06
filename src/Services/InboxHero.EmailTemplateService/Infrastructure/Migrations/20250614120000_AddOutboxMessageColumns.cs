using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.EmailTemplateService.Infrastructure.Migrations;

/// <inheritdoc />
public partial class AddOutboxMessageColumns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "ProcessedOn",
            table: "OutboxMessages",
            type: "datetime2",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Error",
            table: "OutboxMessages",
            type: "nvarchar(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "RetryCount",
            table: "OutboxMessages",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "TimeToLive",
            table: "OutboxMessages",
            type: "int",
            nullable: true);

        migrationBuilder.DropIndex(
            name: "IX_OutboxMessages_Processed_OccurredOn",
            table: "OutboxMessages");

        migrationBuilder.DropIndex(
            name: "IX_OutboxMessages_TenantId",
            table: "OutboxMessages");

        // Filtered covering index for unprocessed messages (SqlOutboxProcessor poll query)
        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_Unprocessed_OccurredOn",
            table: "OutboxMessages",
            column: "OccurredOn",
            filter: "Processed = 0")
            .Annotation("SqlServer:Include", new[] { "Type", "Payload", "TenantId", "Processed", "ProcessedOn", "Error", "RetryCount", "TimeToLive" });

        // Index for SqlOutboxCleaner purge query
        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_Processed_ProcessedOn",
            table: "OutboxMessages",
            columns: new[] { "Processed", "ProcessedOn" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_OutboxMessages_Unprocessed_OccurredOn",
            table: "OutboxMessages");

        migrationBuilder.DropIndex(
            name: "IX_OutboxMessages_Processed_ProcessedOn",
            table: "OutboxMessages");

        migrationBuilder.DropColumn(
            name: "ProcessedOn",
            table: "OutboxMessages");

        migrationBuilder.DropColumn(
            name: "Error",
            table: "OutboxMessages");

        migrationBuilder.DropColumn(
            name: "RetryCount",
            table: "OutboxMessages");

        migrationBuilder.DropColumn(
            name: "TimeToLive",
            table: "OutboxMessages");

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_Processed_OccurredOn",
            table: "OutboxMessages",
            columns: new[] { "Processed", "OccurredOn" });

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_TenantId",
            table: "OutboxMessages",
            column: "TenantId");
    }
}
