using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.EmailTemplateService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTemplateThumbnailAndHasContent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasContent",
                table: "EmailTemplates",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ThumbnailBlobPath",
                table: "EmailTemplates",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HasContent",
                table: "EmailTemplates");

            migrationBuilder.DropColumn(
                name: "ThumbnailBlobPath",
                table: "EmailTemplates");
        }
    }
}
