#nullable disable

using Microsoft.EntityFrameworkCore.Migrations;

namespace InboxHero.TenantManagementService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SeedDevData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Development-only seed data must not be in environment-agnostic migrations.
            // Seed local/dev memberships from a development-only startup seeder instead.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No-op.
        }
    }
}
