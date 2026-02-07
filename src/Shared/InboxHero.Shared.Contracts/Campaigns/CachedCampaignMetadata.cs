namespace InboxHero.Shared.Contracts.Campaigns;

public sealed record CachedCampaignMetadata
{
    public string FromName { get; init; } = default!;
    public string FromEmail { get; init; } = default!;
    public string Subject { get; init; } = default!;
}
