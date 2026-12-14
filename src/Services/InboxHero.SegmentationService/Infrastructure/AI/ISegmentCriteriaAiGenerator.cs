namespace InboxHero.SegmentationService.Infrastructure.AI;

public interface ISegmentCriteriaAiGenerator
{
    Task<SegmentAiGenerationOutcome> GenerateAsync(
        string userPrompt,
        IReadOnlyList<ResolvedCustomFieldItem> customFields,
        IReadOnlyList<SegmentAiCandidateCampaign> candidateCampaigns,
        IReadOnlyList<SegmentPromptFewShotExample> fewShotExamples,
        CancellationToken cancellationToken = default);
}
