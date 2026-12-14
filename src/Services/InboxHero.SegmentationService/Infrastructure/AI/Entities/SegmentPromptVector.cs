namespace InboxHero.SegmentationService.Infrastructure.AI.Entities;

public sealed class SegmentPromptVector
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid? TenantId { get; set; }

    public string NormalizedPrompt { get; set; } = string.Empty;

    public string PromptText { get; set; } = string.Empty;

    public string CriteriaJson { get; set; } = string.Empty;

    public Vector Embedding { get; set; } = new(new float[DeterministicEmbeddingHelper.DefaultDimensions]);

    public bool IsUserConfirmed { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
