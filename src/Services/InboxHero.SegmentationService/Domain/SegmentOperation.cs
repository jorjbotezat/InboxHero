namespace InboxHero.SegmentationService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<SegmentOperation>))]
public enum SegmentOperation
{
    And,
    Or
}
