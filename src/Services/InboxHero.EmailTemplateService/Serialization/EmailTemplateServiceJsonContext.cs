namespace InboxHero.EmailTemplateService.Serialization;

/// <summary>
/// Source-generated JSON context for EmailTemplateService domain events and DTOs.
/// </summary>
[JsonSerializable(typeof(EmailTemplateCreatedDomainEvent))]
[JsonSerializable(typeof(EmailTemplateUpdatedDomainEvent))]
[JsonSerializable(typeof(EmailTemplateContentUpdatedDomainEvent))]
[JsonSerializable(typeof(EmailTemplatePublishedDomainEvent))]
[JsonSerializable(typeof(EmailTemplateDeletedDomainEvent))]
[JsonSerializable(typeof(TemplateResponse))]
[JsonSerializable(typeof(TemplateContentResponse))]
[JsonSerializable(typeof(PaginatedResult<TemplateResponse>))]
[JsonSerializable(typeof(CreateTemplateRequest))]
[JsonSerializable(typeof(UpdateTemplateRequest))]
[JsonSerializable(typeof(UploadContentRequest))]
[JsonSerializable(typeof(ImageInfoResponse))]
[JsonSerializable(typeof(IReadOnlyList<ImageInfoResponse>))]
[JsonSerializable(typeof(PaginatedResult<ImageInfoResponse>))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class EmailTemplateServiceJsonContext : JsonSerializerContext;
