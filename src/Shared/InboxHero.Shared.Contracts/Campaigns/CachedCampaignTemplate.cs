namespace InboxHero.Shared.Contracts.Campaigns;

public sealed record CachedCampaignTemplate
{
    public required Guid TemplateId { get; init; }
    public required string HtmlTemplate { get; init; }
}
