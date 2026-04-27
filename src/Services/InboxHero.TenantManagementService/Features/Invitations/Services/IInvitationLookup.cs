namespace InboxHero.TenantManagementService.Features.Invitations.Services;

public interface IInvitationLookup
{
    Task<Invitation> GetInvitationAsync(
        string? token,
        string? completionToken,
        CancellationToken ct);

    Task<Invitation> GetInvitationForUpdateAsync(
        string? token,
        string? completionToken,
        CancellationToken ct);

    Task<Invitation> GetInvitationByTokenAsync(
        string token,
        CancellationToken ct);

    Task<Invitation> GetInvitationByTokenForUpdateAsync(
        string token,
        CancellationToken ct);

    Task<Invitation> GetInvitationByCompletionTokenAsync(
        string completionToken,
        CancellationToken ct);

    Task<Invitation> GetInvitationByCompletionTokenForUpdateAsync(
        string completionToken,
        CancellationToken ct);
}
