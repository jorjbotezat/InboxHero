namespace InboxHero.CampaignService.Domain;

public readonly record struct TriggerDefinition
{
    public TriggerType Type { get; init; }
    public Guid SegmentId { get; init; }

    public TriggerDefinition(TriggerType type, Guid segmentId)
    {
        if (segmentId == Guid.Empty)
        {
            throw new ArgumentException("SegmentId cannot be empty.", nameof(segmentId));
        }

        if (type != TriggerType.SegmentCriteria)
        {
            throw new ArgumentException($"Unsupported trigger type '{type}'.", nameof(type));
        }

        Type = type;
        SegmentId = segmentId;
    }
}
