namespace InboxHero.TenantManagementService.Infrastructure;

public sealed class TenantManagementOptions
{
    public const string SectionName = "TenantManagement";

    [Required]
    public string BaseUrl { get; init; } = string.Empty;

    [Required]
    public string FrontendBaseUrl { get; init; } = string.Empty;

    public string FrontendClientId { get; init; } = "inboxhero-web";
}
