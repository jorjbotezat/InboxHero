using System.Text.Json.Serialization;

using InboxHero.EmailTemplateService.Events;
using InboxHero.EmailTemplateService.Features.Templates;
using InboxHero.EmailTemplateService.Features.Templates.Create;
using InboxHero.EmailTemplateService.Features.Templates.GetContent;
using InboxHero.EmailTemplateService.Features.Templates.Images;
using InboxHero.EmailTemplateService.Features.Templates.Update;
using InboxHero.EmailTemplateService.Features.Templates.UploadContent;
using InboxHero.Shared.Kernel.Results;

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
[JsonSerializable(typeof(UploadImageResult))]
[JsonSerializable(typeof(TenantImageResponse))]
[JsonSerializable(typeof(IReadOnlyList<TenantImageResponse>))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class EmailTemplateServiceJsonContext : JsonSerializerContext;
