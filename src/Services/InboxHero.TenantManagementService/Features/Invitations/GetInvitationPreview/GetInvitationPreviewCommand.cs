using InboxHero.TenantManagementService.Features.Invitations;
using InboxHero.TenantManagementService.Features.Invitations.Services;

namespace InboxHero.TenantManagementService.Features.Invitations.GetInvitationPreview;

public sealed record GetInvitationPreviewCommand(string? Token, string? CompletionToken) : IRequest<InvitationPreviewResponse>;

public sealed class GetInvitationPreviewHandler(
    IInvitationLookup invitationLookup,
    IKeycloakService keycloakService,
    TenantManagementDbContext db) : IRequestHandler<GetInvitationPreviewCommand, InvitationPreviewResponse>
{
    public async Task<InvitationPreviewResponse> Handle(GetInvitationPreviewCommand request, CancellationToken ct)
    {
        var invitation = await invitationLookup.GetInvitationAsync(request.Token, request.CompletionToken, ct);

        invitation.EnsureCanBeAccepted();

        var tenantName = await db.Tenants
            .Where(t => t.Id == invitation.TenantId)
            .Select(t => t.Name)
            .FirstOrDefaultAsync(ct)
            ?? invitation.TenantId.ToString();

        var user = await keycloakService.GetUserByEmailAsync(
            invitation.InviteeEmail,
            ct);
        var requiresPasswordSetup = await keycloakService.RequiresPasswordSetupAsync(
            user.Id,
            ct);

        return new InvitationPreviewResponse(
            invitation.TenantId,
            tenantName,
            invitation.InviteeEmail,
            invitation.Roles.ToArray(),
            invitation.ExpiresAt,
            requiresPasswordSetup);
    }
}
