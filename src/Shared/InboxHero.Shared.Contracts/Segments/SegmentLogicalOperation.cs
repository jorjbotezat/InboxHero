namespace InboxHero.Shared.Contracts.Segments;

[JsonConverter(typeof(JsonStringEnumConverter<SegmentLogicalOperation>))]
public enum SegmentLogicalOperation
{
    And,
    Or
}
