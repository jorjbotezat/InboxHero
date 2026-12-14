using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

namespace InboxHero.AnalyticsService.Infrastructure.Migrations;

/// <inheritdoc />
public partial class AddCampaignSnapshotEmbedding : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:vector", ",,");

        migrationBuilder.AddColumn<Vector>(
            name: "Embedding",
            table: "CampaignSnapshots",
            type: "vector(768)",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_CampaignSnapshots_Embedding",
            table: "CampaignSnapshots",
            column: "Embedding")
            .Annotation("Npgsql:IndexMethod", "hnsw")
            .Annotation("Npgsql:IndexOperators", new[] { "vector_cosine_ops" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_CampaignSnapshots_Embedding",
            table: "CampaignSnapshots");

        migrationBuilder.DropColumn(
            name: "Embedding",
            table: "CampaignSnapshots");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:vector", ",,");
    }
}
