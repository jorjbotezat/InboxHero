namespace InboxHero.Shared.Contracts.Campaigns;

public sealed record CachedCampaignMetadata
{
    public required string FromName { get; init; }
    public required string FromEmail { get; init; }
    public required string Subject { get; init; }
    public required string Name { get; init; }
}
