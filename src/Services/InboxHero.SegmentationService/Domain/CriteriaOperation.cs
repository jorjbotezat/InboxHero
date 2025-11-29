using System.Text.Json.Serialization;

namespace InboxHero.SegmentationService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CriteriaOperation
{
    Equals,
    NotEquals,
    Contains,
    GreaterThan,
    LessThan,
}
