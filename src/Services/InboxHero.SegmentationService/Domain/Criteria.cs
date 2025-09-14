namespace InboxHero.SegmentationService.Domain;

public sealed class Criteria
{
    public string? Field { get; private set; }
    public string? Value { get; private set; }
    public CriteriaOperation? Operation { get; private set; }
    public SegmentOperation? SegmentOperation { get; private set; }
    public List<Criteria>? SubCriteria { get; private set; }

    public bool IsLeaf => SubCriteria is null || SubCriteria.Count == 0;

    // Leaf criteria
    public Criteria(string field, CriteriaOperation operation, string value)
    {
        Field = field;
        Operation = operation;
        Value = value;
    }

    // Group criteria
    public Criteria(SegmentOperation segmentOperation, List<Criteria> subCriteria)
    {
        SegmentOperation = segmentOperation;
        SubCriteria = subCriteria;
    }

    private Criteria() { }
}
