using System.Text.Json.Serialization;

using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;
using InboxHero.ContactManagement.Features.Contacts.Stats;
using InboxHero.ContactManagementApi.Events;
using InboxHero.Shared.Contracts.Contacts;

namespace InboxHero.ContactManagementApi.Serialization;

/// <summary>
/// Source-generated JSON context for ContactManagementApi domain events and DTOs.
/// </summary>
[JsonSerializable(typeof(ContactCreatedDomainEvent))]
[JsonSerializable(typeof(ContactUpdatedDomainEvent))]
[JsonSerializable(typeof(ContactDeletedDomainEvent))]
[JsonSerializable(typeof(ContactSchemaCreatedDomainEvent))]
[JsonSerializable(typeof(ContactSchemaUpdatedDomainEvent))]
[JsonSerializable(typeof(ContactSearchDocument))]
[JsonSerializable(typeof(ContactStatsResponse))]
[JsonSerializable(typeof(ContactSchema))]
[JsonSerializable(typeof(FieldDefinition))]
[JsonSerializable(typeof(List<FieldDefinition>))]
[JsonSerializable(typeof(Dictionary<string, string?>))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class ContactManagementJsonContext : JsonSerializerContext;
