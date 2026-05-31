using System.Text.Json.Serialization;

using InboxHero.Shared.Contracts.Analytics;
using InboxHero.Shared.Contracts.Messaging;
using InboxHero.Shared.Contracts.Templates;
using InboxHero.Shared.Contracts.Tenants;

namespace InboxHero.Shared.Contracts.Serialization;

/// <summary>
/// Source-generated JSON context for shared contract types serialized across services.
/// </summary>
[JsonSerializable(typeof(OutboxEnvelope))]
[JsonSerializable(typeof(AnalyticsEventIngested))]
[JsonSerializable(typeof(AnalyticsEventType))]
[JsonSerializable(typeof(EmailTemplateDeletedDomainEvent))]
[JsonSerializable(typeof(TenantCreatedEvent))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class SharedContractsJsonContext : JsonSerializerContext;
