using System.Text.Json.Serialization;

using InboxHero.SegmentationService.Events;
using InboxHero.SegmentationService.Features.Segments.Export.Start;
using InboxHero.Shared.Exports;

namespace InboxHero.SegmentationService.Serialization;

/// <summary>
/// Source-generated JSON context for SegmentationService domain events and contracts.
/// </summary>
[JsonSerializable(typeof(SegmentCreatedDomainEvent))]
[JsonSerializable(typeof(SegmentUpdatedDomainEvent))]
[JsonSerializable(typeof(SegmentDeletedDomainEvent))]
[JsonSerializable(typeof(ExportJobSnapshot))]
[JsonSerializable(typeof(ExportJobStatus))]
[JsonSerializable(typeof(StartSegmentExportResponse))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class SegmentationServiceJsonContext : JsonSerializerContext;
