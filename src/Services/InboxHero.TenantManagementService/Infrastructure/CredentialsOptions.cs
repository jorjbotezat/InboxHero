namespace InboxHero.TenantManagementService.Infrastructure;

public sealed class CredentialsOptions
{
    [Required]
    public string Secret { get; init; } = string.Empty;
}
