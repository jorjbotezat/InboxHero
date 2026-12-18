namespace InboxHero.AnalyticsService.Domain;

public sealed class CampaignSnapshot
{
    public Guid Id { get; set; }
    public Guid CampaignId { get; set; }
    public Guid TenantId { get; set; }
    public string CampaignName { get; set; } = default!;
    public string FromName { get; set; } = default!;
    public string FromEmail { get; set; } = default!;
    public string Subject { get; set; } = default!;

    public Guid SegmentId { get; set; }
    public string SegmentName { get; set; } = default!;
    public string SegmentCriteriaJson { get; set; } = default!;

    public Guid TemplateId { get; set; }
    public string HtmlTemplate { get; set; } = default!;

    public int RecipientCount { get; set; }
    public bool RecipientsPersisted { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Vector? Embedding { get; set; }
}
