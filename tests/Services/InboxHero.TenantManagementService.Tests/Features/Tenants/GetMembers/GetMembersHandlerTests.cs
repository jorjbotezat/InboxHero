using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Tenants.GetMembers;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features.Tenants.GetMembers;

public sealed class GetMembersHandlerTests
{
    [Fact]
    public void Tenant_member_status_is_serialized_as_a_displayable_string()
    {
        var response = new TenantMemberResponse(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            "pending@example.test",
            [InboxHeroRoles.Analyst],
            TenantMemberStatus.Pending,
            DateTime.UtcNow.AddHours(1));

        var json = JsonSerializer.Serialize(response);

        json.Should().Contain("\"Status\":\"Pending\"");
    }

    [Fact]
    public async Task Handle_returns_active_members_and_live_pending_invitations_for_the_requested_tenant()
    {
        await using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Target tenant");
        tenant.AddMembership("active-user", "active@example.test", [InboxHeroRoles.Analyst]);
        db.Tenants.Add(tenant);
        db.Tenants.Add(Tenant.Create(otherTenantId, "Other tenant"));

        var pendingInvitation = Invitation(tenantId, "pending@example.test");
        db.Invitations.Add(pendingInvitation);
        db.Invitations.Add(Invitation(otherTenantId, "other@example.test"));
        await db.SaveChangesAsync();

        var handler = CreateHandler(db);

        var result = await handler.Handle(new GetMembersQuery(tenantId), CancellationToken.None);

        result.Should().HaveCount(2);
        result.Should().ContainSingle(member =>
            member.UserEmail == "active@example.test" &&
            member.Status == TenantMemberStatus.Active &&
            member.UserId == "active-user" &&
            member.InvitationExpiresAt == null);
        result.Should().ContainSingle(member =>
            member.Id == pendingInvitation.Id &&
            member.UserEmail == "pending@example.test" &&
            member.Status == TenantMemberStatus.Pending &&
            member.UserId == null &&
            member.InvitationExpiresAt == pendingInvitation.ExpiresAt);
    }

    [Fact]
    public async Task Handle_excludes_consumed_revoked_and_expired_invitations()
    {
        await using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var consumed = Invitation(tenantId, "consumed@example.test");
        consumed.Accept();
        var revoked = Invitation(tenantId, "revoked@example.test");
        revoked.Revoke();
        var expired = Invitation(tenantId, "expired@example.test", DateTime.UtcNow.AddMinutes(-1));

        db.Invitations.AddRange(consumed, revoked, expired);
        await db.SaveChangesAsync();

        var handler = CreateHandler(db);

        var result = await handler.Handle(new GetMembersQuery(tenantId), CancellationToken.None);

        result.Should().BeEmpty();
    }

    private static GetMembersHandler CreateHandler(TenantManagementDbContext db) =>
        new(db, NullLogger<GetMembersHandler>.Instance);

    private static TenantManagementDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static Invitation Invitation(Guid tenantId, string email, DateTime? expiresAt = null) =>
        new()
        {
            TenantId = tenantId,
            InviteeEmail = email,
            Roles = [InboxHeroRoles.Analyst],
            Token = Convert.ToHexString(Guid.NewGuid().ToByteArray()),
            ExpiresAt = expiresAt ?? DateTime.UtcNow.AddHours(1)
        };
}
