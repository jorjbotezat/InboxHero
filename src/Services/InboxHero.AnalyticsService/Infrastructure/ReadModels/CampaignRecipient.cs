namespace InboxHero.AnalyticsService.Infrastructure.ReadModels;

public sealed class CampaignRecipient
{
    public Guid Id { get; set; }
    public Guid CampaignId { get; set; }
    public Guid TenantId { get; set; }
    public Guid ContactId { get; set; }
    public string ContactContent { get; set; } = default!;
    public DateTimeOffset CreatedAt { get; set; }
}
