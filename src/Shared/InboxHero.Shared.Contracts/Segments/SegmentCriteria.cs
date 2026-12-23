namespace InboxHero.Shared.Contracts.Segments;

[method: JsonConstructor]
public sealed class SegmentCriteria(
    string? field = null,
    string? value = null,
    SegmentCriteriaOperation? operation = null,
    SegmentLogicalOperation? segmentOperation = null,
    List<SegmentCriteria>? subCriteria = null)
{
    public string? Field { get; init; } = field;
    public string? Value { get; init; } = value;
    public SegmentCriteriaOperation? Operation { get; init; } = operation;
    public SegmentLogicalOperation? SegmentOperation { get; init; } = segmentOperation;
    public List<SegmentCriteria>? SubCriteria { get; init; } = subCriteria;

    [JsonIgnore]
    public bool IsLeaf => SubCriteria is null || SubCriteria.Count == 0;
}
