using System.Text.Json.Serialization;

using InboxHero.EmailTemplateService.Events;
using InboxHero.EmailTemplateService.Features.Templates;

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
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class EmailTemplateServiceJsonContext : JsonSerializerContext;
