using System.Text.Json.Serialization;

namespace InboxHero.SegmentationService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SegmentOperation
{
    And,
    Or
}
