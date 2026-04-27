namespace InboxHero.TenantManagementService.Features.Invitations.Services;

public static class InvitationTokenHasher
{
    public static string Hash(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new BadRequestException("Invitation token is required.");
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
