namespace InboxHero.SegmentationService.Infrastructure.AI;

public sealed record SegmentAiDraft(
    string? SuggestedName,
    string? Explanation,
    List<string>? Warnings,
    Criteria? Criteria);
