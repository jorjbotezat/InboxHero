using FluentAssertions;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Invitations.GetInvitationPreview;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class GetInvitationPreviewHandlerTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task Handle_ValidToken_ReturnsPreviewWithRequiresPasswordStatus()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Acme Corp"));

        var rawToken = "raw-preview-token";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "invitee@acme.com",
            Roles = ["TenantOwner", "CampaignManager"],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-1", "invitee@acme.com", "invitee@acme.com", true, true, []);
        keycloakService.GetUserByEmailAsync("invitee@acme.com", Arg.Any<CancellationToken>()).Returns(user);
        keycloakService.RequiresPasswordSetupAsync("u-1", Arg.Any<CancellationToken>()).Returns(true);

        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<GetInvitationPreviewHandler>>();

        var handler = new GetInvitationPreviewHandler(db, lookup, keycloakService, logger);
        var query = new GetInvitationPreviewQuery(rawToken);

        var response = await handler.Handle(query, CancellationToken.None);

        response.Should().NotBeNull();
        response.TenantName.Should().Be("Acme Corp");
        response.InviteeEmail.Should().Be("invitee@acme.com");
        response.Roles.Should().BeEquivalentTo("TenantOwner", "CampaignManager");
        response.RequiresPasswordSetup.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_ExpiredInvitation_ThrowsBadRequestException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Acme Corp"));

        var rawToken = "expired-token";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "invitee@acme.com",
            Roles = ["TenantOwner"],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddHours(-1)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<GetInvitationPreviewHandler>>();

        var handler = new GetInvitationPreviewHandler(db, lookup, keycloakService, logger);
        var query = new GetInvitationPreviewQuery(rawToken);

        var act = () => handler.Handle(query, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*expired*");
    }

    [Fact]
    public async Task Handle_NonExistentToken_ThrowsNotFoundException()
    {
        using var db = CreateDbContext();
        var keycloakService = Substitute.For<IKeycloakService>();
        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<GetInvitationPreviewHandler>>();

        var handler = new GetInvitationPreviewHandler(db, lookup, keycloakService, logger);
        var query = new GetInvitationPreviewQuery("nonexistent");

        var act = () => handler.Handle(query, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>().WithMessage("*not found*");
    }
}
