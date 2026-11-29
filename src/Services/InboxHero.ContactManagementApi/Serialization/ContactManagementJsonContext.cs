using System.Text.Json.Serialization;

using InboxHero.ContactManagement.Features.Contacts.Create;
using InboxHero.ContactManagement.Features.Contacts.Stats;
using InboxHero.ContactManagementApi.Events;
using InboxHero.ContactManagementApi.Features.Contacts.Export.Start;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
using InboxHero.ContactManagementApi.Features.Contacts.Import.GetConflicts;
using InboxHero.ContactManagementApi.Features.Contacts.Import.ResolveConflicts;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;
using InboxHero.ContactManagementApi.Features.Contacts.Update;
using InboxHero.ContactManagementApi.Features.Schema.Upsert;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Exports;

namespace InboxHero.ContactManagementApi.Serialization;

/// <summary>
/// Source-generated JSON context for ContactManagementApi domain events and contracts.
/// </summary>
[JsonSerializable(typeof(ContactCreatedDomainEvent))]
[JsonSerializable(typeof(ContactUpdatedDomainEvent))]
[JsonSerializable(typeof(ContactDeletedDomainEvent))]
[JsonSerializable(typeof(ContactImportJobQueuedEvent))]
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
[JsonSerializable(typeof(AnalyzeCsvImportResponse))]
[JsonSerializable(typeof(CsvColumnMappingItem))]
[JsonSerializable(typeof(CsvTargetFieldKind))]
[JsonSerializable(typeof(StageCsvImportRequest))]
[JsonSerializable(typeof(CsvImportJobResponse))]
[JsonSerializable(typeof(DuplicateHandlingMode))]
[JsonSerializable(typeof(CsvImportConflictsResponse))]
[JsonSerializable(typeof(CsvImportConflictRowItem))]
[JsonSerializable(typeof(ContactFieldSnapshotItem))]
[JsonSerializable(typeof(ResolveCsvImportConflictsRequest))]
[JsonSerializable(typeof(CsvConflictDecisionItem))]
[JsonSerializable(typeof(CsvConflictResolutionAction))]
[JsonSerializable(typeof(CsvImportProgressResponse))]
[JsonSerializable(typeof(StartContactsExportResponse))]
[JsonSerializable(typeof(ExportJobSnapshot))]
[JsonSerializable(typeof(ExportJobStatus))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class ContactManagementJsonContext : JsonSerializerContext;
