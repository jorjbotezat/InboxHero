namespace InboxHero.AnalyticsService.Domain;

public sealed class CampaignLink : Entity
{
    public CampaignLink(Guid id, Guid tenantId, Guid campaignId, string originalUrl, int position)
    {
        if (id == Guid.Empty)
        {
            throw new ValidationException(nameof(Id), "Id cannot be empty");
        }

        if (tenantId == Guid.Empty)
        {
            throw new ValidationException(nameof(tenantId), "TenantId cannot be empty");
        }

        if (campaignId == Guid.Empty)
        {
            throw new ValidationException(nameof(campaignId), "CampaignId cannot be empty");
        }

        if (string.IsNullOrWhiteSpace(originalUrl))
        {
            throw new ValidationException(nameof(originalUrl), "OriginalUrl cannot be empty");
        }

        Id = id;
        TenantId = tenantId;
        CampaignId = campaignId;
        OriginalUrl = originalUrl.Trim();
        Position = position;
    }

    public Guid CampaignId { get; private set; }
    public string OriginalUrl { get; private set; } = null!;
    public int Position { get; private set; }
}
