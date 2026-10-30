using System.Text.Json.Serialization;

using InboxHero.SegmentationService.Events;

namespace InboxHero.SegmentationService.Serialization;

/// <summary>
/// Source-generated JSON context for SegmentationService domain events and DTOs.
/// </summary>
[JsonSerializable(typeof(SegmentCreatedDomainEvent))]
[JsonSerializable(typeof(SegmentUpdatedDomainEvent))]
[JsonSerializable(typeof(SegmentDeletedDomainEvent))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class SegmentationServiceJsonContext : JsonSerializerContext;
