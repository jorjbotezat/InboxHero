namespace InboxHero.SegmentationService.Infrastructure.AI;

public sealed record SegmentAiCandidateCampaign(
    Guid CampaignId,
    string CampaignName,
    string Subject,
    IReadOnlyList<ResolvedCampaignLinkItem> Links);
