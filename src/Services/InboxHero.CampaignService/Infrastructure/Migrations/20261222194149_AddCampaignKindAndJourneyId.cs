#nullable disable

namespace InboxHero.CampaignService.Infrastructure.Migrations;

/// <inheritdoc />
public partial class AddCampaignKindAndJourneyId : Migration
{
    private static readonly string[] TenantJourneyColumns = ["TenantId", "JourneyId"];
    private static readonly string[] TenantKindColumns = ["TenantId", "Kind"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<Guid>(
            name: "SegmentId",
            table: "Campaigns",
            type: "uniqueidentifier",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uniqueidentifier");

        migrationBuilder.AddColumn<Guid>(
            name: "JourneyId",
            table: "Campaigns",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "Kind",
            table: "Campaigns",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateIndex(
            name: "IX_Campaigns_TenantId_JourneyId",
            table: "Campaigns",
            columns: TenantJourneyColumns,
            filter: "[JourneyId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Campaigns_TenantId_Kind",
            table: "Campaigns",
            columns: TenantKindColumns);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Campaigns_TenantId_JourneyId",
            table: "Campaigns");

        migrationBuilder.DropIndex(
            name: "IX_Campaigns_TenantId_Kind",
            table: "Campaigns");

        migrationBuilder.DropColumn(
            name: "JourneyId",
            table: "Campaigns");

        migrationBuilder.DropColumn(
            name: "Kind",
            table: "Campaigns");

        migrationBuilder.AlterColumn<Guid>(
            name: "SegmentId",
            table: "Campaigns",
            type: "uniqueidentifier",
            nullable: false,
            defaultValue: Guid.Empty,
            oldClrType: typeof(Guid),
            oldType: "uniqueidentifier",
            oldNullable: true);
    }
}
