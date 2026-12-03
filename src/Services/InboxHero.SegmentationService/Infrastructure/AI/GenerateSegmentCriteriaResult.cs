namespace InboxHero.SegmentationService.Infrastructure.AI;

public sealed record GenerateSegmentCriteriaResult(
    bool IsUnavailable,
    string? UnavailableReason,
    GenerateSegmentCriteriaResponse? Response)
{
    public static GenerateSegmentCriteriaResult Success(GenerateSegmentCriteriaResponse response) =>
        new(false, null, response);

    public static GenerateSegmentCriteriaResult Unavailable(string reason) =>
        new(true, reason, null);
}
