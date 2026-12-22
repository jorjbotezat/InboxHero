namespace InboxHero.JourneyService.Features.Journeys;

public sealed record JourneyResponse(
    Guid Id,
    Guid TenantId,
    string Name,
    string? Description,
    JourneyStatus Status,
    ReEnrollmentPolicy ReEnrollmentPolicy,
    int? ActiveVersionNumber,
    JourneyGraphDefinition DraftDefinition,
    DateTime? PublishedAt,
    DateTime? StoppedAt,
    DateTime CreatedAt,
    DateTime? LastModifiedAt)
{
    public static JourneyResponse FromEntity(Journey journey)
    {
        var graph = JsonSerializer.Deserialize(
            journey.DraftDefinitionJson,
            JourneyServiceJsonContext.Default.JourneyGraphDefinition)
            ?? new JourneyGraphDefinition([]);

        return new JourneyResponse(
            journey.Id,
            journey.TenantId,
            journey.Name,
            journey.Description,
            journey.Status,
            journey.ReEnrollmentPolicy,
            journey.ActiveVersionNumber,
            graph,
            journey.PublishedAt,
            journey.StoppedAt,
            journey.CreatedAt,
            journey.LastModifiedAt);
    }
}
