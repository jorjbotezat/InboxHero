namespace InboxHero.TemplateCatalogService.Serialization;

/// <summary>
/// Source-generated JSON context for TemplateCatalogService DTOs and models.
/// </summary>
[JsonSerializable(typeof(CatalogTemplateResponse))]
[JsonSerializable(typeof(CatalogTemplateContentResponse))]
[JsonSerializable(typeof(PaginatedResult<CatalogTemplateResponse>))]
[JsonSerializable(typeof(CreateCatalogTemplateRequest))]
[JsonSerializable(typeof(UpdateCatalogTemplateRequest))]
[JsonSerializable(typeof(UploadCatalogTemplateContentRequest))]
[JsonSerializable(typeof(SeedCatalogResponse))]
[JsonSerializable(typeof(TemplateSeedMetadata))]
[JsonSerializable(typeof(IReadOnlyList<string>))]
[JsonSerializable(typeof(List<string>))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class TemplateCatalogServiceJsonContext : JsonSerializerContext
{
}
