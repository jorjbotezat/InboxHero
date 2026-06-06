namespace InboxHero.CampaignService.Features.Journeys;

public sealed record JourneyResponse(
    Guid Id,
    Guid TenantId,
    string Name,
    JourneyStatus Status,
    Guid SegmentId,
    Guid TemplateId,
    string FromName,
    string FromEmail,
    string Subject,
    DateTime CreatedAt,
    DateTime? LastModifiedAt)
{
    public static JourneyResponse FromEntity(AutomationJourney journey)
    {
        var firstAction = journey.Actions
            .OrderBy(action => action.StepOrder)
            .First();

        return new JourneyResponse(
            Id: journey.Id,
            TenantId: journey.TenantId,
            Name: journey.Name,
            Status: journey.Status,
            SegmentId: journey.TriggerDefinition.SegmentId,
            TemplateId: firstAction.TemplateId,
            FromName: firstAction.FromName,
            FromEmail: firstAction.FromEmail,
            Subject: firstAction.Subject,
            CreatedAt: journey.CreatedAt,
            LastModifiedAt: journey.LastModifiedAt);
    }
}
