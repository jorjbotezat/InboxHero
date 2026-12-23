namespace InboxHero.JourneyService.Infrastructure.Execution;

public static class BehavioralCriteriaHelper
{
    public static async ValueTask<bool> EvaluateAsync(
        IJourneyExternalClients externalClients,
        Guid tenantId,
        Guid contactId,
        SegmentCriteriaOperation operation,
        string value,
        CancellationToken cancellationToken)
    {
        var parts = value.Split(':', 2);
        if (!Guid.TryParse(parts[0], out var campaignId))
        {
            return false;
        }

        Guid? linkId = parts.Length == 2 && Guid.TryParse(parts[1], out var parsedLink) ? parsedLink : null;
        var (checkType, negate) = operation switch
        {
            SegmentCriteriaOperation.HasOpenedCampaign => (EngagementCheckType.EmailOpened, false),
            SegmentCriteriaOperation.HasNotOpenedCampaign => (EngagementCheckType.EmailOpened, true),
            SegmentCriteriaOperation.HasClickedLink => (EngagementCheckType.LinkClicked, false),
            SegmentCriteriaOperation.HasNotClickedLink => (EngagementCheckType.LinkClicked, true),
            SegmentCriteriaOperation.HasClickedSpecificLink => (EngagementCheckType.SpecificLinkClicked, false),
            SegmentCriteriaOperation.HasNotClickedSpecificLink => (EngagementCheckType.SpecificLinkClicked, true),
            _ => (EngagementCheckType.EmailSent, false)
        };

        var matched = await externalClients.CheckContactsEngagementAsync(
            tenantId, campaignId, [contactId], checkType, linkId, cancellationToken);
        var hasEngagement = matched.Contains(contactId);
        return negate ? !hasEngagement : hasEngagement;
    }
}
