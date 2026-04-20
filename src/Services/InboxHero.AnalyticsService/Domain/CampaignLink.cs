namespace InboxHero.AnalyticsService.Domain;

public sealed class CampaignLink : Entity
{
    // Private parameterless constructor for EF Core materialization
    #pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor
    private CampaignLink() { }
    #pragma warning restore CS8618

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

        Id = id;
        TenantId = tenantId;
        CampaignId = campaignId;
        OriginalUrl = new HttpUrl(originalUrl);
        Position = position;
    }

    public Guid CampaignId { get; private set; }
    public HttpUrl OriginalUrl { get; private set; }
    public int Position { get; private set; }
}
