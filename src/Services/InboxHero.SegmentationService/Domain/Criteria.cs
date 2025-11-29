using System.Text.Json.Serialization;

namespace InboxHero.SegmentationService.Domain;

public sealed class Criteria
{
    public string? Field { get; init; }
    public string? Value { get; init; }
    public CriteriaOperation? Operation { get; init; }
    public SegmentOperation? SegmentOperation { get; init; }
    public List<Criteria>? SubCriteria { get; init; }

    public bool IsLeaf => SubCriteria is null || SubCriteria.Count == 0;

    // Single constructor for both manual creation and JSON deserialization
    [JsonConstructor]
    public Criteria(
        string? field = null, 
        string? value = null, 
        CriteriaOperation? operation = null,
        SegmentOperation? segmentOperation = null, 
        List<Criteria>? subCriteria = null)
    {
        Field = field;
        Value = value;
        Operation = operation;
        SegmentOperation = segmentOperation;
        SubCriteria = subCriteria;
    }

    // Factory methods for creating criteria programmatically
    public static Criteria Leaf(string field, CriteriaOperation operation, string value) =>
        new(field: field, value: value, operation: operation);

    public static Criteria Group(SegmentOperation segmentOperation, params Criteria[] children) =>
        new(segmentOperation: segmentOperation, subCriteria: children?.ToList());
}
