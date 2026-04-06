using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.TenantManagementService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Init : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "TenantMemberships",
                keyColumn: "Id",
                keyValue: new Guid("a0000000-0000-0000-0000-000000000001"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "TenantMemberships",
                columns: new[] { "Id", "Roles", "TenantId", "UserEmail", "UserId" },
                values: new object[] { new Guid("a0000000-0000-0000-0000-000000000001"), "[\"TenantOwner\"]", new Guid("08fa3a83-ceec-411c-90f8-fff7b98f27af"), "owner@inboxhero.local", "22efff06-41c5-4e7a-9351-cfa56595eb51" });
        }
    }
}
