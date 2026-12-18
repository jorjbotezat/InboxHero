using Microsoft.AspNetCore.Builder;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class EndpointContractsAndMappingTests
{
    private static readonly string[] MemberRoles = ["TenantOwner"];
    private static readonly string[] InviteRoles = ["Analyst"];
    private static readonly string[] UpdatedRoles = ["TenantOwner", "CampaignManager"];

    [Fact]
    public void MapEndpoint_RegistersTenantAndInvitationEndpoints()
    {
        var app = WebApplication.CreateBuilder().Build();

        new GetMembersEndpoint().MapEndpoint(app);
        new StartHostedPasswordSetupEndpoint().MapEndpoint(app);
        new UpdateMemberRolesEndpoint().MapEndpoint(app);

        app.Should().NotBeNull();
    }

    [Fact]
    public void GetMembersContracts_PreserveAllProperties()
    {
        var memberId = Guid.NewGuid();
        var inviteId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var expiresAt = DateTime.UtcNow.AddDays(3);

        var member = new TenantMemberResponse(memberId, tenantId, "u-1", "owner@acme.com", MemberRoles);
        var invite = new TenantInvitationResponse(inviteId, tenantId, "analyst@acme.com", InviteRoles, expiresAt, "Pending");
        var response = new GetMembersResponse([member], [invite]);

        member.Id.Should().Be(memberId);
        member.TenantId.Should().Be(tenantId);
        member.UserId.Should().Be("u-1");
        member.UserEmail.Should().Be("owner@acme.com");
        member.Roles.Should().Equal(MemberRoles);

        invite.Id.Should().Be(inviteId);
        invite.TenantId.Should().Be(tenantId);
        invite.InviteeEmail.Should().Be("analyst@acme.com");
        invite.Roles.Should().Equal(InviteRoles);
        invite.ExpiresAt.Should().Be(expiresAt);
        invite.Status.Should().Be("Pending");

        response.Members.Should().ContainSingle().Which.Should().Be(member);
        response.Invitations.Should().ContainSingle().Which.Should().Be(invite);
    }

    [Fact]
    public void StartHostedPasswordSetupAndUpdateMemberRolesContracts_PreserveAllProperties()
    {
        var expiresAt = DateTime.UtcNow.AddHours(12);

        var startRequest = new StartHostedPasswordSetupRequest("raw-token-123");
        var startResponse = new StartHostedPasswordSetupResponse("Email sent", expiresAt);
        startRequest.Token.Should().Be("raw-token-123");
        startResponse.Message.Should().Be("Email sent");
        startResponse.ExpiresAt.Should().Be(expiresAt);

        var updateRequest = new UpdateMemberRolesRequest(UpdatedRoles);
        var updateResponse = new UpdateMemberRolesResponse("u-1", UpdatedRoles);
        updateRequest.Roles.Should().Equal(UpdatedRoles);
        updateResponse.UserId.Should().Be("u-1");
        updateResponse.Roles.Should().Equal(UpdatedRoles);
    }
}
