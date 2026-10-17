using System.Text.Json.Serialization;

using InboxHero.ContactManagement.Features.Contacts.Create;
using InboxHero.ContactManagement.Features.Contacts.Stats;
using InboxHero.ContactManagementApi.Events;
using InboxHero.ContactManagementApi.Features.Contacts.Update;
using InboxHero.ContactManagementApi.Features.Schema.Upsert;
using InboxHero.Shared.Contracts.Contacts;

namespace InboxHero.ContactManagementApi.Serialization;

/// <summary>
/// Source-generated JSON context for ContactManagementApi domain events and DTOs.
/// </summary>
[JsonSerializable(typeof(ContactCreatedDomainEvent))]
[JsonSerializable(typeof(ContactUpdatedDomainEvent))]
[JsonSerializable(typeof(ContactDeletedDomainEvent))]
[JsonSerializable(typeof(ContactSearchDocument))]
[JsonSerializable(typeof(ContactCustomFieldsDocument))]
[JsonSerializable(typeof(ContactFieldType))]
[JsonSerializable(typeof(ContactStatsResponse))]
[JsonSerializable(typeof(Contact))]
[JsonSerializable(typeof(PaginatedResult<Contact>))]
[JsonSerializable(typeof(ContactSchema))]
[JsonSerializable(typeof(CustomFieldDefinition))]
[JsonSerializable(typeof(CreateContactRequest))]
[JsonSerializable(typeof(UpdateContactRequest))]
[JsonSerializable(typeof(UpsertContactSchemaRequest))]
[JsonSerializable(typeof(CustomFieldDefinitionDto))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class ContactManagementJsonContext : JsonSerializerContext;
