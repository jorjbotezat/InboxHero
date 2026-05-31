using System.Text.Json.Serialization;

using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;
using InboxHero.ContactManagement.Features.Contacts.Import;
using InboxHero.ContactManagement.Features.Contacts.Stats;
using InboxHero.ContactManagementApi.Events;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Contracts.Tenants;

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
[JsonSerializable(typeof(TenantCreatedEvent))]
[JsonSerializable(typeof(UploadImportFileResponse))]
[JsonSerializable(typeof(ImportJobResponse))]
[JsonSerializable(typeof(StartImportRequest))]
[JsonSerializable(typeof(ImportJobStatus))]
[JsonSerializable(typeof(DuplicateStrategy))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class ContactManagementJsonContext : JsonSerializerContext;
