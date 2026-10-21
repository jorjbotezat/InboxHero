using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.TemplateCatalogService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CatalogTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Subject = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    HtmlBlobPath = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    DesignJsonBlobPath = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    HasContent = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogTemplates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CatalogTemplates_Category",
                table: "CatalogTemplates",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_CatalogTemplates_IsActive",
                table: "CatalogTemplates",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_CatalogTemplates_Slug",
                table: "CatalogTemplates",
                column: "Slug",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CatalogTemplates");
        }
    }
}
