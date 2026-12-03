namespace InboxHero.SegmentationService.Infrastructure.AI;

public interface ISegmentPromptMemoryService
{
    Task<IReadOnlyList<SegmentPromptFewShotExample>> GetFewShotExamplesAsync(
        Guid tenantId,
        Vector queryVector,
        int maxExamples = 3,
        CancellationToken cancellationToken = default);

    Task LearnConfirmedPromptAsync(
        Guid tenantId,
        string promptText,
        Criteria finalCriteria,
        CancellationToken cancellationToken = default);
}
