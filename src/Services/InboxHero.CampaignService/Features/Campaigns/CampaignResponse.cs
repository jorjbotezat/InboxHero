namespace InboxHero.CampaignService.Features.Campaigns;

public sealed record CampaignResponse(
    Guid Id,
    Guid TenantId,
    string Name,
    Guid TemplateId,
    Guid? SegmentId,
    string FromName,
    string FromEmail,
    string Subject,
    CampaignStatus Status,
    DateTime? ScheduledAt,
    DateTime? CompletedAt,
    int TotalRecipients,
    int EmailsSent,
    int EmailsFailed,
    DateTime CreatedAt,
    DateTime? LastModifiedAt,
    CampaignKind Kind = CampaignKind.Broadcast,
    Guid? JourneyId = null)
{
    public CampaignResponse(Campaign campaign) : this(
        Id: campaign.Id,
        TenantId: campaign.TenantId,
        Name: campaign.Name,
        TemplateId: campaign.TemplateId,
        SegmentId: campaign.SegmentId,
        FromName: campaign.FromName,
        FromEmail: campaign.FromEmail,
        Subject: campaign.Subject,
        Status: campaign.Status,
        ScheduledAt: campaign.ScheduledAt,
        CompletedAt: campaign.CompletedAt,
        TotalRecipients: campaign.TotalRecipients,
        EmailsSent: campaign.EmailsSent,
        EmailsFailed: campaign.EmailsFailed,
        CreatedAt: campaign.CreatedAt,
        LastModifiedAt: campaign.LastModifiedAt,
        Kind: campaign.Kind,
        JourneyId: campaign.JourneyId)
    { }
}
