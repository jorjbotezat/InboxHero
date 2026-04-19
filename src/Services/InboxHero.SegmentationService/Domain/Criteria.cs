
namespace InboxHero.SegmentationService.Domain;

[method: JsonConstructor]
public sealed class Criteria(
    string? field = null,
    string? value = null,
    CriteriaOperation? operation = null,
    SegmentOperation? segmentOperation = null,
    IReadOnlyList<Criteria>? subCriteria = null)
{
    public string? Field { get; init; } = field;
    public string? Value { get; init; } = value;
    public CriteriaOperation? Operation { get; init; } = operation;
    public SegmentOperation? SegmentOperation { get; init; } = segmentOperation;
    public IReadOnlyList<Criteria>? SubCriteria { get; init; } = subCriteria;

    public bool IsLeaf => SubCriteria is null || SubCriteria.Count == 0;
}
