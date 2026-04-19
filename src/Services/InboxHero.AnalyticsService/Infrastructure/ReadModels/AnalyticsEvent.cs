namespace InboxHero.AnalyticsService.Infrastructure.ReadModels;

public sealed class AnalyticsEvent
{
    public string Id { get; set; } = default!;
    public AnalyticsEventType EventType { get; set; }
    public Guid CampaignId { get; set; }
    public Guid ContactId { get; set; }
    public Guid TenantId { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public Guid? LinkId { get; set; }
    public string? Url { get; set; }
    public string? UserAgent { get; set; }
    public string? IpHash { get; set; }
}
