namespace InboxHero.SegmentationService.Infrastructure.AI;

public sealed record SegmentAiGenerationOutcome(
    bool IsUnavailable,
    string? UnavailableReason,
    SegmentAiDraft? Draft,
    string? ModelId,
    string? FailureReason = null)
{
    public static SegmentAiGenerationOutcome Success(SegmentAiDraft draft, string? modelId) =>
        new(false, null, draft, modelId);

    public static SegmentAiGenerationOutcome Unavailable(string reason) =>
        new(true, reason, null, null);

    public static SegmentAiGenerationOutcome Failed(string reason, string? modelId = null) =>
        new(false, null, null, modelId, reason);
}
