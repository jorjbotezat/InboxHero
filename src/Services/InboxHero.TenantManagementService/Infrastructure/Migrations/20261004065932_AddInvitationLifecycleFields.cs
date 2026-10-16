using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InboxHero.TenantManagementService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInvitationLifecycleFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HostedSetupCompletionTokenHash",
                table: "Invitations",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "KeycloakCompletedAt",
                table: "Invitations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PasswordSetupStartedAt",
                table: "Invitations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invitations_HostedSetupCompletionTokenHash",
                table: "Invitations",
                column: "HostedSetupCompletionTokenHash",
                unique: true,
                filter: "[HostedSetupCompletionTokenHash] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invitations_HostedSetupCompletionTokenHash",
                table: "Invitations");

            migrationBuilder.DropColumn(
                name: "HostedSetupCompletionTokenHash",
                table: "Invitations");

            migrationBuilder.DropColumn(
                name: "KeycloakCompletedAt",
                table: "Invitations");

            migrationBuilder.DropColumn(
                name: "PasswordSetupStartedAt",
                table: "Invitations");
        }
    }
}
