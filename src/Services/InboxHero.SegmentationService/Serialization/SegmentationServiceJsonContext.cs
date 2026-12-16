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
[JsonSerializable(typeof(Segment))]
[JsonSerializable(typeof(PaginatedResult<Segment>))]
[JsonSerializable(typeof(PaginatedResult<ContactSearchDocument>))]
[JsonSerializable(typeof(Criteria))]
[JsonSerializable(typeof(CriteriaOperation))]
[JsonSerializable(typeof(SegmentOperation))]
[JsonSerializable(typeof(ContactFieldType))]
[JsonSerializable(typeof(CreateSegmentRequest))]
[JsonSerializable(typeof(CreateSegmentResponse))]
[JsonSerializable(typeof(UpdateSegmentRequest))]
[JsonSerializable(typeof(GenerateSegmentCriteriaRequest))]
[JsonSerializable(typeof(GenerateSegmentCriteriaResponse))]
[JsonSerializable(typeof(ResolvedCampaignMetadataItem))]
[JsonSerializable(typeof(ResolvedCampaignLinkItem))]
[JsonSerializable(typeof(ResolvedCustomFieldItem))]
[JsonSerializable(typeof(IReadOnlyList<ResolvedCustomFieldItem>))]
[JsonSerializable(typeof(SegmentAiCandidateCampaign))]
[JsonSerializable(typeof(IReadOnlyList<SegmentAiCandidateCampaign>))]
[JsonSerializable(typeof(PreviewSegmentRequest))]
[JsonSerializable(typeof(PreviewSegmentResponse))]
[JsonSerializable(typeof(SegmentAiDraft))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
public partial class SegmentationServiceJsonContext : JsonSerializerContext;
