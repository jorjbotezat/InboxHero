using FluentAssertions;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class CreateInvitationHandlerTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task Handle_ValidRequest_CreatesInvitationAndReturnsUrl()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var invitationLookup = new InvitationLookup(db);
        var options = Options.Create(new TenantManagementOptions { FrontendBaseUrl = "https://app.inboxhero.local" });
        var logger = Substitute.For<ILogger<CreateInvitationHandler>>();

        var handler = new CreateInvitationHandler(db, keycloakService, invitationLookup, options, logger);
        var command = new CreateInvitationCommand(tenantId, "invitee@acme.com", ["TenantOwner"]);

        var response = await handler.Handle(command, CancellationToken.None);

        response.Should().NotBeNull();
        response.InviteeEmail.Should().Be("invitee@acme.com");
        response.InvitationUrl.Should().StartWith("https://app.inboxhero.local/auth/accept-invitation?token=");

        var stored = await db.Invitations.FirstOrDefaultAsync(i => i.Id == response.Id, cancellationToken: TestContext.Current.CancellationToken);
        stored.Should().NotBeNull();
        stored.TenantId.Should().Be(tenantId);
        stored.InviteeEmail.Should().Be("invitee@acme.com");
        stored.Roles.Should().BeEquivalentTo("TenantOwner");
        stored.Token.Should().HaveLength(64); // SHA-256 hex hash
        stored.IsExpired.Should().BeFalse();

        await keycloakService.Received(1).EnsureUserExistsByEmailAsync("invitee@acme.com", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_InvalidRole_ThrowsBadRequestException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Acme"));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var invitationLookup = new InvitationLookup(db);
        var options = Options.Create(new TenantManagementOptions { FrontendBaseUrl = "https://app.inboxhero.local" });
        var logger = Substitute.For<ILogger<CreateInvitationHandler>>();

        var handler = new CreateInvitationHandler(db, keycloakService, invitationLookup, options, logger);
        var command = new CreateInvitationCommand(tenantId, "invitee@acme.com", ["SuperAdminRole"]);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*Invalid role*");
    }

    [Fact]
    public async Task Handle_ExistingMember_ThrowsConflictException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme");
        tenant.AddMembership("u-1", "existing@acme.com", ["TenantOwner"]);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var invitationLookup = new InvitationLookup(db);
        var options = Options.Create(new TenantManagementOptions { FrontendBaseUrl = "https://app.inboxhero.local" });
        var logger = Substitute.For<ILogger<CreateInvitationHandler>>();

        var handler = new CreateInvitationHandler(db, keycloakService, invitationLookup, options, logger);
        var command = new CreateInvitationCommand(tenantId, "existing@acme.com", ["Analyst"]);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>().WithMessage("*already a member*");
    }

    [Fact]
    public async Task Handle_ActiveInvitationAlreadyExists_ThrowsConflictException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Acme"));
        db.Invitations.Add(new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "pending@acme.com",
            Roles = ["TenantOwner"],
            Token = "existing_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var invitationLookup = new InvitationLookup(db);
        var options = Options.Create(new TenantManagementOptions { FrontendBaseUrl = "https://app.inboxhero.local" });
        var logger = Substitute.For<ILogger<CreateInvitationHandler>>();

        var handler = new CreateInvitationHandler(db, keycloakService, invitationLookup, options, logger);
        var command = new CreateInvitationCommand(tenantId, "pending@acme.com", ["Analyst"]);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>().WithMessage("*active invitation already exists*");
    }
}
