namespace InboxHero.Shared.Contracts.Campaigns;

public sealed class CachedCampaignMetadata
{
    public string FromName { get; set; } = default!;
    public string FromEmail { get; set; } = default!;
    public string Subject { get; set; } = default!;
}
