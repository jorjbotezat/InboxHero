namespace InboxHero.Shared.Contracts.Segments;

public sealed record CachedSegment
{
    public required string SegmentId { get; init; }
    public required string TenantId { get; init; }
    public required string Name { get; init; }
    public required string CriteriaJson { get; init; }
}
