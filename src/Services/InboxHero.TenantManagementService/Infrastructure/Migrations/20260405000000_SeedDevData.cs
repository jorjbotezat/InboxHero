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
            // DEV SEED DATA: owner@inboxhero.local as TenantOwner in the dev tenant
            // Tenant ID matches Keycloak realm-export.json group ID
            // UserId is a PLACEHOLDER — Keycloak auto-generates user IDs on first import.
            // After starting Keycloak for the first time, query the Keycloak Admin API
            // to get the actual user ID for owner@inboxhero.local and update this record.
            migrationBuilder.InsertData(
                table: "TenantMemberships",
                columns: new[] { "Id", "TenantId", "UserId", "UserEmail", "Roles" },
                values: new object[]
                {
                    new Guid("a0000000-0000-0000-0000-000000000001"),
                    new Guid("08fa3a83-ceec-411c-90f8-fff7b98f27af"),
                    "00000000-0000-0000-0000-000000000002", // DEV PLACEHOLDER: Replace with actual Keycloak sub after first startup
                    "owner@inboxhero.local",
                    "[\"TenantOwner\"]" // Raw JSON — EF value converter not applied in migrations
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "TenantMemberships",
                keyColumn: "Id",
                keyValue: new Guid("a0000000-0000-0000-0000-000000000001"));
        }
    }
}
