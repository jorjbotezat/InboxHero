using System.Text.Json.Serialization;

namespace InboxHero.SegmentationService.Domain;

public sealed class Criteria
{
    [JsonInclude] public string? Field { get; private set; }
    [JsonInclude] public string? Value { get; private set; }
    [JsonInclude] public CriteriaOperation? Operation { get; private set; }
    [JsonInclude] public SegmentOperation? SegmentOperation { get; private set; }
    [JsonInclude] public List<Criteria>? SubCriteria { get; private set; }

    public bool IsLeaf => SubCriteria is null || SubCriteria.Count == 0;

    [JsonConstructor]
    public Criteria() { }
}
