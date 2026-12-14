namespace InboxHero.SegmentationService.Infrastructure.AI;

public sealed record SegmentPromptFewShotExample(
    string PromptText,
    string SanitizedCriteriaJson,
    double Similarity,
    bool IsTenantSpecific);
