using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.CampaignService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RemoveDailyAndMonthlyLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DailyLimit",
                table: "Campaigns");

            migrationBuilder.DropColumn(
                name: "MonthlyLimit",
                table: "Campaigns");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DailyLimit",
                table: "Campaigns",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MonthlyLimit",
                table: "Campaigns",
                type: "int",
                nullable: true);
        }
    }
}
