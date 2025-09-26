using System.Text.Json.Serialization;

namespace InboxHero.SegmentationService.Domain;

public sealed class Criteria
{
    [JsonInclude] public string? Field { get; private set; }
    [JsonInclude] public string? Value { get; private set; }
    [JsonInclude] public CriteriaOperation? Operation { get; private set; }
    [JsonInclude] public SegmentOperation? SegmentOperation { get; private set; }

    private readonly List<Criteria> _subCriteria = [];
    [JsonInclude] public IReadOnlyList<Criteria> SubCriteria => _subCriteria;

    public bool IsLeaf => _subCriteria.Count == 0;

    [JsonConstructor]
    private Criteria(string? field, string? value, CriteriaOperation? operation,
        SegmentOperation? segmentOperation, List<Criteria>? subCriteria)
    {
        Field = field;
        Value = value;
        Operation = operation;
        SegmentOperation = segmentOperation;
        if (subCriteria is not null && subCriteria.Count > 0)
            _subCriteria.AddRange(subCriteria);
    }

    private Criteria() { }

    public static Criteria Leaf(string field, CriteriaOperation operation, string value) =>
        new(field, value, operation, null, null);

    public static Criteria Group(SegmentOperation segmentOperation, params Criteria[] children) =>
        new(null, null, null, segmentOperation, children?.ToList());

    public Criteria AddChildren(params Criteria[] children)
    {
        if (children is null || children.Length == 0) return this;
        _subCriteria.AddRange(children);
        return this;
    }
}
