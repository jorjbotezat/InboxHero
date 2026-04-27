namespace InboxHero.TenantManagementService.Infrastructure;

public sealed class TenantManagementOptions
{
    public const string SectionName = "TenantManagement";

    [Required]
    public string FrontendBaseUrl { get; init; } = string.Empty;
}
