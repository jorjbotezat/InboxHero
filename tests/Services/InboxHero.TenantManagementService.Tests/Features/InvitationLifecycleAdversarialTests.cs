using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;
using InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;
using InboxHero.TenantManagementService.Features.Invitations.GetInvitationPreview;
using InboxHero.TenantManagementService.Features.Invitations.RevokeInvitation;
using InboxHero.TenantManagementService.Features.Invitations.StartHostedPasswordSetup;
using InboxHero.TenantManagementService.Features.Tenants.GetMembers;
using InboxHero.TenantManagementService.Features.Tenants.RemoveMember;
using InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class InvitationLifecycleAdversarialTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task Adversarial_DoubleAcceptance_WithToken_ThrowsConflict()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Test Org"));

        var rawToken = "tok-12345678901234567890123456789012";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "invitee@test.org",
            Roles = [InboxHeroRoles.CampaignManager],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-adv-1", "invitee@test.org", "invitee@test.org", true, true, []);
        keycloakService.GetUserByEmailAsync("invitee@test.org", Arg.Any<CancellationToken>()).Returns(user);
        keycloakService.RequiresPasswordSetupAsync("u-adv-1", Arg.Any<CancellationToken>()).Returns(false);

        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();
        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);

        // 1st acceptance should succeed
        var response1 = await handler.Handle(new AcceptInvitationCommand(rawToken, null, "u-adv-1"), CancellationToken.None);
        response1.TenantId.Should().Be(tenantId);

        // 2nd acceptance attempt must throw ConflictException
        var act2 = () => handler.Handle(new AcceptInvitationCommand(rawToken, null, "u-adv-1"), CancellationToken.None);
        await act2.Should().ThrowAsync<ConflictException>().WithMessage("*already been accepted*");
    }

    [Fact]
    public async Task Adversarial_DoubleAcceptance_WithCompletionToken_ThrowsConflict()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Test Org"));

        var rawToken = "raw-tok";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);
        var rawCompletion = "raw-comp-tok";
        var completionHash = InvitationTokenHasher.HashToken(rawCompletion);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "invitee2@test.org",
            Roles = [InboxHeroRoles.TemplateDesigner],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invite.MarkPasswordSetupStarted(completionHash);
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-adv-2", "invitee2@test.org", "invitee2@test.org", true, true, []);
        keycloakService.GetUserByEmailAsync("invitee2@test.org", Arg.Any<CancellationToken>()).Returns(user);
        keycloakService.RequiresPasswordSetupAsync("u-adv-2", Arg.Any<CancellationToken>()).Returns(false);

        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();
        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);

        // 1st acceptance via completion token
        var resp = await handler.Handle(new AcceptInvitationCommand(null, rawCompletion), CancellationToken.None);
        resp.TenantId.Should().Be(tenantId);

        // 2nd acceptance attempt via completion token
        var actComp = () => handler.Handle(new AcceptInvitationCommand(null, rawCompletion), CancellationToken.None);
        await actComp.Should().ThrowAsync<ConflictException>().WithMessage("*already been accepted*");

        // 3rd acceptance attempt via original token
        var actTok = () => handler.Handle(new AcceptInvitationCommand(rawToken, null, "u-adv-2"), CancellationToken.None);
        await actTok.Should().ThrowAsync<ConflictException>().WithMessage("*already been accepted*");
    }

    [Fact]
    public async Task Adversarial_AcceptanceAfterRevocation_ThrowsBadRequest()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Test Org"));

        var rawToken = "raw-tok-revoked";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "revoked@test.org",
            Roles = [InboxHeroRoles.Analyst],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invite.Revoke();
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();
        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);

        var act = () => handler.Handle(new AcceptInvitationCommand(rawToken, null), CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*revoked*");
    }

    [Fact]
    public async Task Adversarial_RevokeAfterAccepted_ThrowsConflict()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Test Org"));

        var rawToken = "raw-tok-accepted";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "accepted@test.org",
            Roles = [InboxHeroRoles.Analyst],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invite.Accept();
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var logger = Substitute.For<ILogger<RevokeInvitationHandler>>();
        var handler = new RevokeInvitationHandler(db, logger);

        var act = () => handler.Handle(new RevokeInvitationCommand(invite.Id, tenantId, false), CancellationToken.None);
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*already been accepted and cannot be revoked*");
    }

    [Fact]
    public async Task Adversarial_RevokeAlreadyRevoked_ThrowsConflict()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Test Org"));

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "revoked@test.org",
            Roles = [InboxHeroRoles.Analyst],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invite.Revoke();
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var logger = Substitute.For<ILogger<RevokeInvitationHandler>>();
        var handler = new RevokeInvitationHandler(db, logger);

        var act = () => handler.Handle(new RevokeInvitationCommand(invite.Id, tenantId, false), CancellationToken.None);
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*already been revoked*");
    }

    [Fact]
    public async Task Adversarial_CompletionTokenMismatch_ThrowsNotFound()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Test Org"));

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "user@test.org",
            Roles = [InboxHeroRoles.ContactManager],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invite.MarkPasswordSetupStarted(InvitationTokenHasher.HashToken("valid-completion-token"));
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();
        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);

        // Supply mismatched completion token
        var act = () => handler.Handle(new AcceptInvitationCommand(null, "invalid-or-mismatched-completion-token"), CancellationToken.None);
        await act.Should().ThrowAsync<NotFoundException>().WithMessage("*Invitation not found*");
    }

    [Fact]
    public async Task Adversarial_StartPasswordSetup_OnExpiredInvitation_ThrowsBadRequest()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Test Org"));

        var rawToken = "raw-expired-tok";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "expired@test.org",
            Roles = [InboxHeroRoles.TenantOwner],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddHours(-1)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var lookup = new InvitationLookup(db);
        var tmOptions = Options.Create(new TenantManagementOptions { FrontendBaseUrl = "https://app.inboxhero.local" });
        var logger = Substitute.For<ILogger<StartHostedPasswordSetupHandler>>();

        var handler = new StartHostedPasswordSetupHandler(db, lookup, keycloakService, tmOptions, logger);

        var act = () => handler.Handle(new StartHostedPasswordSetupCommand(rawToken), CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*expired*");
    }

    [Fact]
    public async Task Adversarial_StartPasswordSetup_OnRevokedInvitation_ThrowsBadRequest()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Test Org"));

        var rawToken = "raw-revoked-tok";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "revoked@test.org",
            Roles = [InboxHeroRoles.TenantOwner],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invite.Revoke();
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var lookup = new InvitationLookup(db);
        var tmOptions = Options.Create(new TenantManagementOptions { FrontendBaseUrl = "https://app.inboxhero.local" });
        var logger = Substitute.For<ILogger<StartHostedPasswordSetupHandler>>();

        var handler = new StartHostedPasswordSetupHandler(db, lookup, keycloakService, tmOptions, logger);

        var act = () => handler.Handle(new StartHostedPasswordSetupCommand(rawToken), CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*revoked*");
    }

    [Fact]
    public async Task Adversarial_CreateInvitation_WhenPreviousExpiredOrRevoked_Succeeds()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Test Org"));

        // Add an expired invite
        db.Invitations.Add(new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "reinvited@test.org",
            Roles = [InboxHeroRoles.TenantOwner],
            Token = "expired_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(-5)
        });

        // Add a revoked invite
        var revokedInvite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "reinvited@test.org",
            Roles = [InboxHeroRoles.Analyst],
            Token = "revoked_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(5)
        };
        revokedInvite.Revoke();
        db.Invitations.Add(revokedInvite);

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var lookup = new InvitationLookup(db);
        var options = Options.Create(new TenantManagementOptions { FrontendBaseUrl = "https://app.inboxhero.local" });
        var logger = Substitute.For<ILogger<CreateInvitationHandler>>();

        var handler = new CreateInvitationHandler(db, keycloakService, lookup, options, logger);

        // Creating a new invitation for reinvited@test.org should succeed because all prior invites are inactive
        var response = await handler.Handle(
            new CreateInvitationCommand(tenantId, "reinvited@test.org", [InboxHeroRoles.CampaignManager]),
            CancellationToken.None);

        response.Should().NotBeNull();
        response.InviteeEmail.Should().Be("reinvited@test.org");

        var newInvite = await db.Invitations.FindAsync(new object?[] { response.Id }, TestContext.Current.CancellationToken);
        newInvite.Should().NotBeNull();
        newInvite.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Adversarial_ExistingMember_AcceptingNewRoles_UpdatesMembershipRoles()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Test Org");
        tenant.AddMembership("u-existing", "existing@test.org", [InboxHeroRoles.Analyst]);
        db.Tenants.Add(tenant);

        var rawToken = "new-role-token";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "existing@test.org",
            Roles = [InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-existing", "existing@test.org", "existing@test.org", true, true, []);
        keycloakService.GetUserByEmailAsync("existing@test.org", Arg.Any<CancellationToken>()).Returns(user);

        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();
        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);

        var response = await handler.Handle(
            new AcceptInvitationCommand(rawToken, null, "u-existing"),
            CancellationToken.None);

        response.Roles.Should().BeEquivalentTo(InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager);

        var updatedTenant = await db.Tenants.Include(t => t.Memberships).FirstAsync(t => t.Id == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        var member = updatedTenant.Memberships.Single(m => m.UserId == "u-existing");
        member.Roles.Should().BeEquivalentTo(InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager);

        await keycloakService.Received(1).SetUserTenantRolesAsync(
            "u-existing",
            tenantId,
            Arg.Is<IEnumerable<string>>(r => r != null && r.SequenceEqual(new[] { InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Adversarial_AcceptInvitation_WithNeitherTokenNorCompletionToken_ThrowsBadRequest()
    {
        using var db = CreateDbContext();
        var keycloakService = Substitute.For<IKeycloakService>();
        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();
        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);

        var act = () => handler.Handle(new AcceptInvitationCommand(null, null), CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*Either Token or CompletionToken must be provided*");
    }
}
