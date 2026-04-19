using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.TenantManagementService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "TenantMemberships",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Name",
                table: "TenantMemberships");
        }
    }
}
