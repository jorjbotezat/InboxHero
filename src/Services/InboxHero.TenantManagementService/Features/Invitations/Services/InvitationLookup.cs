namespace InboxHero.TenantManagementService.Features.Invitations.Services;

public sealed class InvitationLookup(TenantManagementDbContext db) : IInvitationLookup
{
    public async Task<Invitation> GetInvitationAsync(
        string? token,
        string? completionToken,
        CancellationToken ct)
    {
        return HasExclusiveToken(token, completionToken)
            ? !string.IsNullOrWhiteSpace(token)
                ? await GetInvitationByTokenAsync(token, ct)
                : await GetInvitationByCompletionTokenAsync(completionToken!, ct)
            : throw new BadRequestException("Provide either the invitation token or the hosted completion token, but not both.");
    }

    public async Task<Invitation> GetInvitationForUpdateAsync(
        string? token,
        string? completionToken,
        CancellationToken ct)
    {
        return HasExclusiveToken(token, completionToken)
            ? !string.IsNullOrWhiteSpace(token)
                ? await GetInvitationByTokenForUpdateAsync(token, ct)
                : await GetInvitationByCompletionTokenForUpdateAsync(completionToken!, ct)
            : throw new BadRequestException("Provide either the invitation token or the hosted completion token, but not both.");
    }

    public async Task<Invitation> GetInvitationByTokenAsync(
        string token,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new BadRequestException("Invitation token is required.");
        }

        var tokenHash = InvitationTokenHasher.Hash(token);

        return await db.Invitations
            .FirstOrDefaultAsync(i => i.Token == tokenHash, ct)
            ?? throw new NotFoundException("Invitation not found");
    }

    public async Task<Invitation> GetInvitationByTokenForUpdateAsync(
        string token,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new BadRequestException("Invitation token is required.");
        }

        var tokenHash = InvitationTokenHasher.Hash(token);

        return await Microsoft.EntityFrameworkCore.RelationalQueryableExtensions
            .FromSqlInterpolated(
                db.Invitations,
                $@"SELECT * FROM Invitations WITH (UPDLOCK, ROWLOCK) WHERE Token = {tokenHash}")
            .AsTracking()
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Invitation not found");
    }

    public async Task<Invitation> GetInvitationByCompletionTokenAsync(
        string completionToken,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(completionToken))
        {
            throw new BadRequestException("Hosted completion token is required.");
        }

        var completionTokenHash = InvitationTokenHasher.Hash(completionToken);

        return await db.Invitations
            .FirstOrDefaultAsync(i => i.HostedSetupCompletionTokenHash == completionTokenHash, ct)
            ?? throw new NotFoundException("Invitation not found");
    }

    public async Task<Invitation> GetInvitationByCompletionTokenForUpdateAsync(
        string completionToken,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(completionToken))
        {
            throw new BadRequestException("Hosted completion token is required.");
        }

        var completionTokenHash = InvitationTokenHasher.Hash(completionToken);

        return await Microsoft.EntityFrameworkCore.RelationalQueryableExtensions
            .FromSqlInterpolated(
                db.Invitations,
                $@"SELECT * FROM Invitations WITH (UPDLOCK, ROWLOCK) WHERE HostedSetupCompletionTokenHash = {completionTokenHash}")
            .AsTracking()
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Invitation not found");
    }

    private static bool HasExclusiveToken(string? token, string? completionToken)
    {
        var hasToken = !string.IsNullOrWhiteSpace(token);
        var hasCompletionToken = !string.IsNullOrWhiteSpace(completionToken);

        return hasToken ^ hasCompletionToken;
    }
}
