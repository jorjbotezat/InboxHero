using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.EmailTemplateService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UpdateBeeFreeColumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "BeeFreeJsonBlobPath",
                table: "EmailTemplates",
                newName: "DesignJsonBlobPath");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "DesignJsonBlobPath",
                table: "EmailTemplates",
                newName: "BeeFreeJsonBlobPath");
        }
    }
}
