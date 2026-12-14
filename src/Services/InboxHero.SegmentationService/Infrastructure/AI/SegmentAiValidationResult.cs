namespace InboxHero.SegmentationService.Infrastructure.AI;

public sealed record SegmentAiValidationResult(
    Criteria? Criteria,
    IReadOnlyList<string> Warnings,
    string? FailureReason);
