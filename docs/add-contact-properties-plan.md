# Implementation Plan: Contact Attributes, Typed Custom Fields, Tenant-Scoped Elasticsearch Indices & Segmentation

## 1. Objective & Context

Extend `InboxHero` so tenants can store richer contact data—both **built-in standard attributes** (`PhoneNumber`, `Company`, `JobTitle`) and **user-defined typed custom fields** (`String`, `Number`, `Date`, `Boolean`) governed by a per-tenant `ContactSchema`—and seamlessly index, sync, filter, and segment contacts using **Index-per-Tenant Elasticsearch indices (`contacts-{tenantId:N}`)**, **SegmentationService**, and the **Angular UI**.

This specification is written to be **self-contained and directly executable by an AI coding agent or multi-agent team**. It includes exact file paths, C# / TypeScript contracts, Cosmos DB & Elasticsearch Index Template mappings, JSON source-generation rules, and verification commands.

```
Working directory: C:\Users\BoteGeo\source\repos\InboxHero\InboxHero
Target branch: feat/contact-custom-fields (branch from chore/upgrade-packages-and-keycloak or master)
```

---

## 2. Architectural Guardrails & Repository Conventions

Any model implementing this plan **MUST** adhere to these repository-wide rules:

1. **Vertical Slice Architecture & Minimal APIs**:
   - Place each endpoint in `Features/<Area>/<FeatureName>/` implementing `IEndpoint` (`src/Shared/InboxHero.Shared/Endpoints/IEndpoint.cs`).
   - `RegisterEndpointExtensions.MapEndpoints` (`src/Shared/InboxHero.Shared/Endpoints/RegisterEndpointExtensions.cs`) automatically prefixes all `IEndpoint` routes with `/api`. Therefore, map routes inside `IEndpoint` as `/contacts/...` (NOT `/api/contacts/...`).
   - Protect contact and schema endpoints with `.RequireAuthorization(InboxHeroPolicies.RequiresContactManager)`.
2. **System.Text.Json Source Generation (Critical)**:
   - Both `ContactManagementApi` (`src/Services/InboxHero.ContactManagementApi/Serialization/ContactManagementJsonContext.cs`) and `SegmentationService` (`src/Services/InboxHero.SegmentationService/Serialization/SegmentationServiceJsonContext.cs`) use source-generated `JsonSerializerContext`.
   - **NEVER use `Dictionary<string, object>`** in domain entities, events, or DTOs—`object` breaks System.Text.Json source generation, boxes primitives into `JsonElement` on deserialization, and fails in EF Core Cosmos DB value conversion.
   - Instead:
     - Store raw contact custom field values on `Contact` as `Dictionary<string, string>` (canonical string representations validated against `ContactSchema`).
     - Store indexed Elasticsearch custom fields on `ContactSearchDocument` in a strongly-typed `ContactCustomFieldsDocument` record containing four typed dictionaries (`Strings`, `Numbers`, `Dates`, `Booleans`).
   - Register all new request/response DTOs and domain events in `ContactManagementJsonContext.cs` and `SharedContractsJsonContext.cs`.
3. **Index-per-Tenant Elasticsearch Architecture (`contacts-{tenantId:N}`)**:
   - Each tenant gets a physically isolated Elasticsearch index named `contacts-{tenantId:N}` (via `ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(Guid tenantId)`).
   - On startup, `ContactManagementApi` ensures a composable **Elasticsearch Index Template** (`contacts-template` matching index pattern `contacts-*`) with `NumberOfShards(1)`, `NumberOfReplicas(0)`, standard contact field mappings, and `dynamic_templates` for `customFields.{string|number|date|boolean}.*`.
   - When a tenant saves their `ContactSchema` (`PUT /api/contacts/schema`), `UpsertContactSchemaCommandHandler` also ensures the tenant's `contacts-{tenantId:N}` index exists.
   - In `SegmentationService`, `SegmentSearchService` targets `ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(segment.TenantId)` and handles missing tenant indices (when a tenant has 0 indexed contacts and no schema yet) by returning an empty result / `0` count when `response.ApiCallDetails.HttpStatusCode == 404`.

---

## 3. End-to-End Architecture Flow

```mermaid
flowchart LR
    subgraph Angular["InboxHero.Web (Angular)"]
        UI_Schema["Custom Fields Settings"]
        UI_Contact["Contact Form & List"]
        UI_Segment["Segment Rule Builder"]
    end

    subgraph ContactApi["InboxHero.ContactManagementApi"]
        SchemaAgg["ContactSchema Aggregate"]
        ContactAgg["Contact Aggregate"]
        Cosmos[("Cosmos DB (Contacts)")]
        EventHandlers["DomainEventHandlers"]
    end

    subgraph Functions["InboxHero.AzureFunctions"]
        ChangeFeed["PublishContactsEvents"]
        SyncDurable["SyncContactsDurable (gRPC)"]
    end

    subgraph Elastic["Elasticsearch (Index-per-Tenant)"]
        ESTemplate["Index Template: contacts-*"]
        ESIndex[("contacts-{tenantId:N}\ncustomFields.{type}.{key}")]
    end

    subgraph SegmentApi["InboxHero.SegmentationService"]
        Validator["ValidCriteriaAttribute"]
        Strategies["ICriteriaQueryStrategy\n(String / Number / Date / Bool)"]
    end

    UI_Schema -->|PUT /api/contacts/schema| SchemaAgg
    SchemaAgg -->|Ensure tenant index| ESIndex
    UI_Contact -->|POST/PUT /api/contacts| ContactAgg
    ContactAgg -->|Validate against| SchemaAgg
    ContactAgg --> Cosmos
    SchemaAgg --> Cosmos
    Cosmos -->|Change Feed Outbox| ChangeFeed
    ChangeFeed -->|Kafka contact-events| EventHandlers
    ESTemplate -.->|Auto-applies mappings| ESIndex
    EventHandlers -->|Index into contacts-{tenantId:N}| ESIndex
    SyncDurable -->|Bulk Index into contacts-{tenantId:N}| ESIndex
    UI_Segment -->|GET /api/contacts/schema| SchemaAgg
    UI_Segment -->|POST/PUT /api/segments| Validator
    Validator --> Strategies
    Strategies -->|Query contacts-{tenantId:N}| ESIndex
```

---

## 4. Detailed Implementation Specification by Stream

### Stream A: Shared Contracts, Aspire Resource Names & Field Path Resolution

#### A1. Update `ResourceNames.cs` (`InboxHero.Shared.Aspire`)
- **File**: `src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs`
- **Changes**: Under `ResourceNames.ElasticsearchIndex`, add the index template constant, pattern, and tenant index helper:
```csharp
public static class ElasticsearchIndex
{
    public const string Contacts = "contacts";
    public const string ContactsTemplateName = "contacts-template";
    public const string ContactsIndexPattern = "contacts-*";
    public const string ContactCampaignInteractions = "contact-campaign-interactions";
    public const string ContactLinkClicks = "contact-link-clicks";
    public const string CampaignEngagements = "campaign-engagements";

    public static string GetTenantContactsIndex(Guid tenantId) =>
        tenantId != Guid.Empty
            ? $"{Contacts}-{tenantId:N}"
            : throw new ArgumentException("TenantId cannot be empty when resolving tenant contacts index.", nameof(tenantId));
}
```

#### A2. Create `ContactFieldType.cs` (`InboxHero.Shared.Contracts`)
- **File**: `src/Shared/InboxHero.Shared.Contracts/Contacts/ContactFieldType.cs`
- **Implementation**:
```csharp
using System.Text.Json.Serialization;

namespace InboxHero.Shared.Contracts.Contacts;

[JsonConverter(typeof(JsonStringEnumConverter<ContactFieldType>))]
public enum ContactFieldType
{
    String,
    Number,
    Date,
    Boolean
}
```

#### A3. Update `ContactSearchDocument.cs` (`InboxHero.Shared.Contracts`)
- **File**: `src/Shared/InboxHero.Shared.Contracts/Contacts/ContactSearchDocument.cs`
- **Changes**:
  - Add standard fields: `PhoneNumber`, `Company`, `JobTitle`.
  - Add `ContactCustomFieldsDocument CustomFields { get; init; } = new();`.
```csharp
using System.Text.Json.Serialization;

namespace InboxHero.Shared.Contracts.Contacts;

public sealed record ContactSearchDocument
{
    public Guid TenantId { get; init; }
    public Guid Id { get; init; }
    public string Email { get; init; } = null!;
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? PhoneNumber { get; init; }
    public string? Company { get; init; }
    public string? JobTitle { get; init; }
    public ContactCustomFieldsDocument CustomFields { get; init; } = new();
    public DateTime CreatedAt { get; init; }
    public DateTime? LastModifiedAt { get; init; }

    public static string ComposeEsId(Guid tenantId, Guid id) => $"{tenantId:N}:{id:N}";
}

public sealed record ContactCustomFieldsDocument
{
    [JsonPropertyName("string")]
    public Dictionary<string, string> Strings { get; init; } = new();

    [JsonPropertyName("number")]
    public Dictionary<string, double> Numbers { get; init; } = new();

    [JsonPropertyName("date")]
    public Dictionary<string, DateTimeOffset> Dates { get; init; } = new();

    [JsonPropertyName("boolean")]
    public Dictionary<string, bool> Booleans { get; init; } = new();
}
```

#### A4. Create `ContactFieldPathResolver.cs` (`InboxHero.Shared.Contracts`)
- **File**: `src/Shared/InboxHero.Shared.Contracts/Contacts/ContactFieldPathResolver.cs`
- **Purpose**: Single source of truth used by both `ContactManagementApi` and `SegmentationService` to validate field names, build Elasticsearch paths, and resolve `ContactFieldType` from a field path without cross-service network calls.
- **Specification**:
  - **Standard Fields Map**:
    - `"email"` $\rightarrow$ `ContactFieldType.String`
    - `"firstName"` $\rightarrow$ `ContactFieldType.String`
    - `"lastName"` $\rightarrow$ `ContactFieldType.String`
    - `"phoneNumber"` $\rightarrow$ `ContactFieldType.String`
    - `"company"` $\rightarrow$ `ContactFieldType.String`
    - `"jobTitle"` $\rightarrow$ `ContactFieldType.String`
    - `"createdAt"` $\rightarrow$ `ContactFieldType.Date`
    - `"lastModifiedAt"` $\rightarrow$ `ContactFieldType.Date`
  - **Reserved Field Names** (cannot be used as custom field keys, case-insensitive):
    - `"id"`, `"tenantId"`, `"email"`, `"firstName"`, `"lastName"`, `"phoneNumber"`, `"company"`, `"jobTitle"`, `"createdAt"`, `"lastModifiedAt"`, `"customFields"`.
  - **Custom Field Key Regex**: `^[a-z][a-z0-9_]{0,63}$` (`snake_case`, max 64 chars).
  - **Helper Methods**:
    - `bool IsValidCustomFieldKey(string key)`
    - `bool IsReservedFieldName(string key)`
    - `string BuildCustomFieldPath(ContactFieldType type, string key)` $\rightarrow$ returns `"customFields.string.{key}"`, `"customFields.number.{key}"`, `"customFields.date.{key}"`, or `"customFields.boolean.{key}"`.
    - `bool TryResolveFieldType(string fieldPath, out ContactFieldType fieldType)`:
      - Checks standard fields map first.
      - Otherwise checks prefix `"customFields.string."`, `"customFields.number."`, `"customFields.date."`, `"customFields.boolean."` and verifies the remainder passes `IsValidCustomFieldKey`.

#### A5. Update `SharedContractsJsonContext.cs`
- **File**: `src/Shared/InboxHero.Shared.Contracts/Serialization/SharedContractsJsonContext.cs`
- Add `[JsonSerializable(typeof(ContactSearchDocument))]`, `[JsonSerializable(typeof(ContactCustomFieldsDocument))]`, and `[JsonSerializable(typeof(ContactFieldType))]`.

---

### Stream B: Contact Domain, Schema Aggregate, Cosmos DB & Tenant-Scoped Elasticsearch (`InboxHero.ContactManagementApi` & `InboxHero.AzureFunctions`)

#### B1. Create `ContactSchema` Aggregate
- **Files**:
  - `src/Services/InboxHero.ContactManagementApi/Domain/ContactSchemaAggregate/CustomFieldDefinition.cs`
  - `src/Services/InboxHero.ContactManagementApi/Domain/ContactSchemaAggregate/ContactSchema.cs`
- **`CustomFieldDefinition` Properties**:
  - `string Name { get; private set; }` (normalized lowercase `snake_case` key, e.g. `lead_score`)
  - `string DisplayName { get; private set; }` (human-friendly label, e.g. `"Lead Score"`, max 100 chars)
  - `ContactFieldType Type { get; private set; }`
  - `bool IsRequired { get; private set; }`
  - `string? ValidationRegex { get; private set; }` (optional, only valid when `Type == ContactFieldType.String`)
  - `string? ErrorMessage { get; private set; }` (optional custom validation message, max 250 chars)
- **`ContactSchema` Aggregate (`AuditableEntity, IAggregateRoot`)**:
  - Deterministic ID per tenant: `Id = tenantId` (one `ContactSchema` document per tenant, partitioned by `TenantId`).
  - `List<CustomFieldDefinition> Fields { get; private set; } = [];`
  - **Domain Methods**:
    - `void ReplaceFields(IEnumerable<CustomFieldDefinition> definitions)`:
      - Enforces max 50 custom fields per tenant.
      - Validates each `Name` via `ContactFieldPathResolver.IsValidCustomFieldKey(name)` and `!ContactFieldPathResolver.IsReservedFieldName(name)` (throws `BadRequestException` if invalid).
      - Rejects duplicate `Name` entries within the schema (throws `BadRequestException`).
      - If `ValidationRegex` is provided: ensures `Type == ContactFieldType.String` and verifies pattern compiles with `new Regex(pattern, RegexOptions.None, TimeSpan.FromMilliseconds(100))` (throws `BadRequestException` on invalid regex).
    - `(Dictionary<string, string> NormalizedFields, ContactCustomFieldsDocument SearchFields) ValidateAndNormalize(IReadOnlyDictionary<string, string?>? inputFields)`:
      - Validates `inputFields` against `Fields`:
        - Rejects any key in `inputFields` that is not defined in `Fields` (throws `BadRequestException($"Unknown custom field '{key}'.")`).
        - For each definition in `Fields`:
          - If value is null/empty: if `definition.IsRequired` is `true`, throws `BadRequestException($"Custom field '{definition.DisplayName}' ({definition.Name}) is required.")`; otherwise skips.
          - If value is present:
            - `ContactFieldType.String`: if `ValidationRegex` is set, matches with a `100ms` timeout; if not matching, throws `BadRequestException(definition.ErrorMessage ?? $"Field '{definition.Name}' does not match required format.")`. Stores in `NormalizedFields[key] = value` and `SearchFields.Strings[key] = value`.
            - `ContactFieldType.Number`: parses with `double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var num)` and `!double.IsNaN(num) && !double.IsInfinity(num)`. Stores `num.ToString("G17", CultureInfo.InvariantCulture)` in `NormalizedFields[key]` and `SearchFields.Numbers[key] = num`.
            - `ContactFieldType.Date`: parses with `DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dto)`. Stores `dto.ToString("O", CultureInfo.InvariantCulture)` in `NormalizedFields[key]` and `SearchFields.Dates[key] = dto`.
            - `ContactFieldType.Boolean`: parses with `bool.TryParse(value, out var b)`. Stores `b ? "true" : "false"` in `NormalizedFields[key]` and `SearchFields.Booleans[key] = b`.
      - **Helper for Projection**:
        - Also provide `ContactCustomFieldsDocument ProjectToSearchFields(IReadOnlyDictionary<string, string>? storedCustomFields)` on `ContactSchema` (used by `ValidateAndNormalize` and by gRPC bulk sync).

#### B2. Update `Contact` & Domain Events
- **File**: `src/Services/InboxHero.ContactManagementApi/Domain/ContactAggregate/Contact.cs`
  - Add properties:
    - `public string? PhoneNumber { get; private set; }`
    - `public string? Company { get; private set; }`
    - `public string? JobTitle { get; private set; }`
    - `public Dictionary<string, string> CustomFields { get; private set; } = new();`
  - Add a parameterless private constructor `private Contact() { }` for EF Core materialization.
  - Update constructor and `Update(...)` method to accept `phoneNumber`, `company`, `jobTitle`, `Dictionary<string, string>? customFields`, and `ContactCustomFieldsDocument? typedCustomFields` (passed to the domain event so the event handler has the strongly-typed `ContactCustomFieldsDocument` without needing an extra DB lookup).
- **Files**:
  - `src/Services/InboxHero.ContactManagementApi/Events/ContactCreatedDomainEvent.cs`
  - `src/Services/InboxHero.ContactManagementApi/Events/ContactUpdatedDomainEvent.cs`
  - `src/Services/InboxHero.ContactManagementApi/EventHandlers/ContactCreatedDomainEventHandler.cs`
  - `src/Services/InboxHero.ContactManagementApi/EventHandlers/ContactUpdatedDomainEventHandler.cs`
  - `src/Services/InboxHero.ContactManagementApi/EventHandlers/ContactDeletedDomainEventHandler.cs`
  - Update `ContactCreatedDomainEvent` and `ContactUpdatedDomainEvent` to include `PhoneNumber`, `Company`, `JobTitle`, and `ContactCustomFieldsDocument? CustomFields`.
  - Update all three Elasticsearch event handlers (`Created`, `Updated`, `Deleted`) to target the **per-tenant index**:
    ```csharp
    var indexName = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(request.TenantId);
    ```
    instead of `ContactEventIndex.IndexNameConst`.
  - In `ContactDeletedDomainEventHandler`, also treat `deleteResponse.ApiCallDetails.HttpStatusCode == 404` as idempotent `NotFound` (in case the tenant's index has not been created yet).

#### B3. Update Cosmos DB Persistence (`ContactManagementDbContext`)
- **Files**:
  - `src/Services/InboxHero.ContactManagementApi/Infrastructure/DbContexts/ContactEntityTypeConfiguration.cs`:
    - Map `PhoneNumber` (`"phoneNumber"`), `Company` (`"company"`), `JobTitle` (`"jobTitle"`), and `CustomFields` (`"customFields"`).
  - Create `src/Services/InboxHero.ContactManagementApi/Infrastructure/DbContexts/ContactSchemaEntityTypeConfiguration.cs`:
    - Configure `HasKey(x => new { x.Id, x.TenantId })` and `HasPartitionKey(x => x.TenantId)`.
    - Map `OwnsMany(x => x.Fields, fb => { fb.ToJsonProperty("fields"); ... })`.
  - `src/Services/InboxHero.ContactManagementApi/Infrastructure/DbContexts/ContactManagementDbContext.cs`:
    - Add `public DbSet<ContactSchema> ContactSchemas { get; set; } = default!;`.

#### B4. Tenant-Scoped Elasticsearch Index Template & Provisioning (`ContactEventIndex.cs` & `ElasticsearchIndexEnsurer.cs`)
- **Files**:
  - `src/Shared/InboxHero.Shared/ElasticSearch/IEventIndex.cs` & `ElasticsearchIndexEnsurer.cs`
  - `src/Services/InboxHero.ContactManagementApi/Infrastructure/Elasticsearch/ContactEventIndex.cs`
- **Changes**:
  1. Introduce `IEventIndexTemplate` in `src/Shared/InboxHero.Shared/ElasticSearch/IEventIndex.cs` (or extend `ElasticsearchIndexEnsurer`):
     - Registers a composable index template via `esClient.Indices.PutIndexTemplateAsync(ResourceNames.ElasticsearchIndex.ContactsTemplateName, ...)` matching `IndexPatterns = [ResourceNames.ElasticsearchIndex.ContactsIndexPattern]` (`"contacts-*"`).
     - Any time a new tenant index `contacts-{tenantId:N}` is created (either explicitly when saving a `ContactSchema` or automatically when indexing the tenant's first contact), Elasticsearch automatically applies the template!
  2. Configure the template mappings in `ContactEventIndex.cs`:
     - Settings: `NumberOfShards(1)`, `NumberOfReplicas(0)`.
     - Standard properties on `ContactSearchDocument`:
       - `TenantId` (`keyword`), `Id` (`keyword`)
       - `Email`, `FirstName`, `LastName`, `PhoneNumber`, `Company`, `JobTitle` (`text` with `.keyword` sub-field)
       - `CreatedAt` (`date`), `LastModifiedAt` (`date`)
     - `DynamicTemplates` on the mapping so any dynamic key under `customFields.string.*`, `customFields.number.*`, `customFields.date.*`, and `customFields.boolean.*` is automatically mapped with its exact type in every tenant's index:
       - `custom_strings`: `PathMatch = "customFields.string.*"`, `Mapping = new TextProperty { Fields = new Properties { { "keyword", new KeywordProperty() } } }`
       - `custom_numbers`: `PathMatch = "customFields.number.*"`, `Mapping = new DoubleNumberProperty()`
       - `custom_dates`: `PathMatch = "customFields.date.*"`, `Mapping = new DateProperty()`
       - `custom_booleans`: `PathMatch = "customFields.boolean.*"`, `Mapping = new BooleanProperty()`

#### B5. Update Contact Endpoints & Add ContactSchema Endpoints
- **Update Contact Create & Update**:
  - `CreateContactEndpoint.cs` & `CreateContactCommand.cs`:
    - Add `PhoneNumber` (`[MaxLength(50)]`), `Company` (`[MaxLength(150)]`), `JobTitle` (`[MaxLength(150)]`), and `Dictionary<string, string?>? CustomFields` to `CreateContactRequest` and `CreateContactCommand`.
    - In `CreateContactCommandHandler`: load tenant's `ContactSchema` (`await dbContext.ContactSchemas.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken)`).
    - If schema exists, call `schema.ValidateAndNormalize(request.CustomFields)`. If schema is null and `request.CustomFields` is non-empty, throw `BadRequestException("No custom fields schema is defined for this tenant.")`.
  - `UpdateContactEndpoint.cs` & `UpdateContactCommand.cs`:
    - Same additions and validation against `ContactSchema`.
- **Create ContactSchema Feature Slice**:
  - `src/Services/InboxHero.ContactManagementApi/Features/Schema/Get/GetContactSchemaEndpoint.cs` (`GET /contacts/schema`, requires `InboxHeroPolicies.RequiresContactManager`) & `GetContactSchemaQuery.cs` (returns existing `ContactSchema` or a transient empty `ContactSchema(tenantId)` if none exists yet).
  - `src/Services/InboxHero.ContactManagementApi/Features/Schema/Upsert/UpsertContactSchemaEndpoint.cs` (`PUT /contacts/schema`, requires `InboxHeroPolicies.RequiresContactManager`) & `UpsertContactSchemaCommand.cs`:
    - Creates or updates the tenant's `ContactSchema` in `ContactManagementDbContext`.
    - Ensures the tenant's Elasticsearch index `ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(request.TenantId)` exists via `esClient.Indices.ExistsAsync` / `esClient.Indices.CreateAsync` (which inherits the `contacts-*` index template).
- **Update `ContactManagementJsonContext.cs`**:
  - Add `[JsonSerializable]` attributes for `Contact`, `ContactSchema`, `CustomFieldDefinition`, `CreateContactRequest`, `UpdateContactRequest`, `UpsertContactSchemaRequest`, and `CustomFieldDefinitionDto`.

#### B6. Update gRPC Contact Export & Durable Sync (`contact_export.proto` & `SyncContactsDurable.cs`)
- **Files**:
  - `src/Services/InboxHero.ContactManagementApi/Grpc/Protos/contact_export.proto`
  - `src/Services/InboxHero.AzureFunctions/Grpc/Protos/contact_export.proto`
  - Add fields to `ContactResponse`:
    ```protobuf
    optional string phone_number = 6;
    optional string company = 7;
    optional string job_title = 8;
    map<string, string> custom_string_fields = 9;
    map<string, double> custom_number_fields = 10;
    map<string, string> custom_date_fields = 11;
    map<string, bool> custom_boolean_fields = 12;
    ```
  - Update `ContactExportGrpcService.cs` to load the tenant's `ContactSchema` once at the start of `StreamContacts`, project each contact's `CustomFields` via `schema.ProjectToSearchFields(contact.CustomFields)`, and populate the protobuf maps.
  - Update `SyncContactsDurable.cs`:
    - Map the new standard and custom fields into `ContactSearchDocument`.
    - In `BulkIndexBatchAsync`, index each tenant's batch into their dedicated tenant index:
      ```csharp
      var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(Guid.Parse(tenantId));
      var response = await elasticsearchClient.BulkAsync(b => b
          .Index(tenantIndex)
          .IndexMany(contacts, (descriptor, doc) =>
              descriptor.Id(ContactSearchDocument.ComposeEsId( doc.TenantId, doc.Id ))));
      ```

---

### Stream C: Tenant-Scoped Search, Typed Query Strategies & Validation (`InboxHero.SegmentationService`)

#### C1. Update `SegmentSearchService.cs` for Tenant-Scoped Indices
- **File**: `src/Services/InboxHero.SegmentationService/Infrastructure/Services/SegmentSearchService.cs`
- **Changes**:
  - Resolve the tenant index dynamically in `GetContactsAsync`, paginated `GetContactsAsync`, and `GetContactCountAsync`:
    ```csharp
    var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(segment.TenantId);
    ```
  - Pass `.Indices(tenantIndex)` on `SearchAsync` and `CountAsync`.
  - If a tenant's index has not been created yet (`response.ApiCallDetails.HttpStatusCode == 404`), gracefully return `[]` / `PaginatedResult<ContactSearchDocument>.Empty(page, pageSize)` / `0L`.

#### C2. Update `ValidCriteriaAttribute.cs`
- **File**: `src/Services/InboxHero.SegmentationService/Domain/ValidCriteriaAttribute.cs`
- **Validation Rules for Leaf Criteria**:
  1. **Campaign Engagement Operations** (`HasOpenedCampaign`, `HasNotOpenedCampaign`, `HasClickedLink`, `HasNotClickedLink`):
     - Require non-empty `Value` (`Field` can be `"id"` or any non-empty placeholder).
  2. **Contact Attribute & Custom Field Operations**:
     - Resolve `ContactFieldType` using `ContactFieldPathResolver.TryResolveFieldType(criteria.Field, out var fieldType)`. If false, return `new ValidationResult($"Unsupported or invalid criteria field '{criteria.Field}'")`.
     - Validate allowed operations & value format by `fieldType`:
       - `ContactFieldType.String`:
         - Allowed operations: `Equals`, `NotEquals`, `Contains`.
       - `ContactFieldType.Number`:
         - Allowed operations: `Equals`, `NotEquals`, `GreaterThan`, `LessThan`.
         - Value must pass `double.TryParse(criteria.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) && !double.IsNaN(num) && !double.IsInfinity(num)`.
       - `ContactFieldType.Date`:
         - Allowed operations: `Equals`, `NotEquals`, `GreaterThan`, `LessThan`.
         - Value must pass `DateTimeOffset.TryParse(criteria.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)`.
       - `ContactFieldType.Boolean`:
         - Allowed operations: `Equals`, `NotEquals`.
         - Value must pass `bool.TryParse(criteria.Value, out _)`.

#### C3. Update Elasticsearch Query Strategies in `InboxHero.SegmentationService`
- **`EqualsQueryStrategy.cs`** (`src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/EqualsQueryStrategy.cs`):
  - Resolve `ContactFieldPathResolver.TryResolveFieldType(field, out var fieldType)`.
  - Build `TermQuery` based on `fieldType`:
    - `ContactFieldType.String`: `Field = field + ".keyword"`, `Value = FieldValue.FromValue(value)`
    - `ContactFieldType.Number`: `Field = field`, `Value = FieldValue.FromValue(double.Parse(value, CultureInfo.InvariantCulture))`
    - `ContactFieldType.Boolean`: `Field = field`, `Value = FieldValue.FromValue(bool.Parse(value))`
    - `ContactFieldType.Date`: `Field = field`, `Value = FieldValue.FromValue(DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal).ToString("O"))`
- **`NotEqualsQueryStrategy.cs`** (`src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/NotEqualsQueryStrategy.cs`):
  - Wrap the exact same typed `TermQuery` (including `.keyword` for `String` fields) inside `new BoolQuery { MustNot = [termQuery] }`.
- **`GreaterThanQueryStrategy.cs`** (`src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/GreaterThanQueryStrategy.cs`):
  - Resolve `ContactFieldPathResolver.TryResolveFieldType(field, out var fieldType)`.
  - If `fieldType == ContactFieldType.Date`:
    ```csharp
    new DateRangeQuery
    {
        Field = new Field(field),
        Gt = DateMath.Anchored(DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal).UtcDateTime)
    };
    ```
  - Otherwise (`ContactFieldType.Number`):
    ```csharp
    new NumberRangeQuery
    {
        Field = new Field(field),
        Gt = double.Parse(value, CultureInfo.InvariantCulture)
    };
    ```
- **`LessThanQueryStrategy.cs`** (`src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/LessThanQueryStrategy.cs`):
  - Same branching between `DateRangeQuery` (`Lt`) and `NumberRangeQuery` (`Lt`).

---

### Stream D: Angular Web Frontend (`InboxHero.Web`)

#### D1. Update Contact Models & `ContactsService`
- **File**: `src/Web/InboxHero.Web/src/app/features/contacts/models/contact.model.ts`
  ```typescript
  export type ContactFieldType = 'String' | 'Number' | 'Date' | 'Boolean';

  export interface CustomFieldDefinition {
    name: string;
    displayName: string;
    type: ContactFieldType;
    isRequired: boolean;
    validationRegex?: string;
    errorMessage?: string;
  }

  export interface ContactSchema {
    id: string;
    tenantId: string;
    fields: CustomFieldDefinition[];
  }

  export interface UpsertContactSchemaRequest {
    fields: CustomFieldDefinition[];
  }

  export interface Contact {
    id: string;
    tenantId: string;
    email: string;
    firstName?: string;
    lastName?: string;
    phoneNumber?: string;
    company?: string;
    jobTitle?: string;
    customFields?: Record<string, string>;
    createdAt: string;
    lastModifiedAt?: string;
  }

  export interface CreateContactRequest {
    email: string;
    firstName?: string;
    lastName?: string;
    phoneNumber?: string;
    company?: string;
    jobTitle?: string;
    customFields?: Record<string, string>;
  }

  export interface UpdateContactRequest {
    firstName?: string;
    lastName?: string;
    phoneNumber?: string;
    company?: string;
    jobTitle?: string;
    customFields?: Record<string, string>;
  }
  ```
- **File**: `src/Web/InboxHero.Web/src/app/features/contacts/contacts.service.ts`
  - Add `getSchema(): Observable<ContactSchema>` (`GET /contacts/schema`) and `updateSchema(request: UpsertContactSchemaRequest): Observable<ContactSchema>` (`PUT /contacts/schema`).

#### D2. Custom Fields Schema Dialog / Management UI
- **Files**:
  - `src/Web/InboxHero.Web/src/app/features/contacts/schema-dialog/contact-schema-dialog.component.ts` (`.html`, `.scss`)
- **Behavior**:
  - Opened from a `"Custom Fields"` button on `ContactListComponent`.
  - Loads current schema via `contactsService.getSchema()`.
  - Allows adding/editing/removing field definitions (`displayName`, auto-generated or editable `snake_case` `name`, `type` select [`String`, `Number`, `Date`, `Boolean`], `isRequired` checkbox, optional `validationRegex` when `type === 'String'`).
  - Saves via `contactsService.updateSchema(...)`.

#### D3. Update Contact Form Dialog & Contact List
- **Files**:
  - `src/Web/InboxHero.Web/src/app/features/contacts/form/contact-form-dialog.component.ts` (`.html`, `.scss`)
  - `src/Web/InboxHero.Web/src/app/features/contacts/list/contact-list.component.ts` (`.html`, `.scss`)
- **Changes**:
  - Add inputs for `phoneNumber`, `company`, and `jobTitle`.
  - Fetch `contactsService.getSchema()` on dialog init and dynamically build a nested `customFields` `FormGroup` with controls matching each `CustomFieldDefinition`:
    - `String` $\rightarrow$ `<input matInput type="text">` (with `Validators.pattern` if `validationRegex` is set)
    - `Number` $\rightarrow$ `<input matInput type="number">`
    - `Date` $\rightarrow$ `<input matInput type="date">`
    - `Boolean` $\rightarrow$ `<mat-checkbox>` or `<mat-select>` (`True` / `False`)
  - In `ContactListComponent`, add `company` and `phoneNumber` columns and a `"Manage Custom Fields"` button in the header toolbar.

#### D4. Update Segment Form Dialog & Segment Contacts View
- **Files**:
  - `src/Web/InboxHero.Web/src/app/features/segments/models/segment.model.ts`
  - `src/Web/InboxHero.Web/src/app/features/segments/form/segment-form-dialog.component.ts` (`.html`, `.scss`)
- **Changes**:
  - Update `CriteriaOperation` in `segment.model.ts` to match backend: `'Equals' | 'NotEquals' | 'Contains' | 'GreaterThan' | 'LessThan'`.
  - Inject `ContactsService` in `SegmentFormDialogComponent` and load `getSchema()` on init.
  - Build `fieldOptions` combining standard fields:
    - `email` (`String`), `firstName` (`String`), `lastName` (`String`), `phoneNumber` (`String`), `company` (`String`), `jobTitle` (`String`), `createdAt` (`Date`)
    - Plus tenant custom fields with value `"customFields.{type.toLowerCase()}.{field.name}"` and label `"{field.displayName} (Custom)"`.
  - Filter available operators per row based on the selected field's `ContactFieldType`:
    - `String`: `Equals`, `NotEquals`, `Contains`
    - `Number` & `Date`: `Equals`, `NotEquals`, `GreaterThan`, `LessThan`
    - `Boolean`: `Equals`, `NotEquals`
  - Render type-appropriate value input (`text`, `number`, `date`, or `true`/`false` dropdown for `Boolean`).

---

## 5. Automated Testing Requirements

Create two new test projects (or add to `tests/Services/`) and wire them into `InboxHero.sln`:
1. **`tests/Services/InboxHero.ContactManagementApi.Tests`**:
   - `ContactSchemaTests.cs`:
     - Rejects reserved field names (`email`, `company`, `id`, etc.) and invalid non-`snake_case` keys.
     - Rejects duplicate field names (case-insensitive).
     - Rejects invalid regex patterns or regex on non-`String` fields.
     - `ValidateAndNormalize` enforces `IsRequired`, rejects unknown keys, validates regex, parses and normalizes `Number`, `Date`, and `Boolean`, and populates `ContactCustomFieldsDocument`.
   - `ContactEventIndexTests.cs`:
     - Verifies `ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(tenantId)` formats `contacts-{tenantId:N}` and throws on `Guid.Empty`.
     - Verifies `ContactSearchDocument` serialization with `ContactManagementJsonContext` and `SharedContractsJsonContext` (ensuring zero reflection/source-gen errors).
2. **`tests/Services/InboxHero.SegmentationService.Tests`**:
   - `ValidCriteriaAttributeTests.cs`:
     - Validates standard fields (`email`, `phoneNumber`, `company`, `jobTitle`, `createdAt`) and custom fields (`customFields.string.industry`, `customFields.number.lead_score`, `customFields.date.renewal_date`, `customFields.boolean.is_vip`).
     - Rejects invalid operator/type combinations (e.g., `GreaterThan` on `String` or `Boolean`; `Contains` on `Number`).
     - Rejects malformed values (e.g., non-numeric string for `customFields.number.*`, invalid date for `customFields.date.*`).
   - `ElasticQueryFactoryTests.cs`:
     - Verifies `EqualsQueryStrategy` and `NotEqualsQueryStrategy` append `.keyword` for `String` fields (`email.keyword`, `customFields.string.tier.keyword`) and do **NOT** append `.keyword` for `Number`, `Date`, or `Boolean` fields (`customFields.number.score`, `customFields.boolean.is_vip`).
     - Verifies `GreaterThanQueryStrategy` and `LessThanQueryStrategy` emit `NumberRangeQuery` for `Number` fields and `DateRangeQuery` for `Date` fields.

---

## 6. Verification Commands & Acceptance Checklist

```powershell
# 1. Build entire backend solution with 0 warnings and 0 errors
dotnet build InboxHero.sln --no-incremental

# 2. Run all unit & integration tests across the solution
dotnet test InboxHero.sln

# 3. Verify Angular production build & TypeScript strict checks
npm --prefix src/Web/InboxHero.Web run build
```

### Acceptance Criteria
- [ ] `Contact` supports `PhoneNumber`, `Company`, `JobTitle`, and `CustomFields` (`Dictionary<string, string>`), persisted in Cosmos DB.
- [ ] `ContactSchema` enforces tenant-scoped custom field definitions (`String`, `Number`, `Date`, `Boolean`, `IsRequired`, `ValidationRegex`) and validates all contact writes.
- [ ] Elasticsearch uses **Index-per-Tenant (`contacts-{tenantId:N}`)** backed by an index template (`contacts-*`) and `dynamic_templates` for `customFields.{string|number|date|boolean}.{key}`.
- [ ] `ContactManagementJsonContext` and `SharedContractsJsonContext` serialize all new events and documents without `object` boxing or source-generation errors.
- [ ] `SegmentationService` queries the tenant-specific `contacts-{tenantId:N}` index (handling 404 gracefully when a tenant has 0 contacts) and builds native Elasticsearch queries (`TermQuery`, `WildcardQuery`, `NumberRangeQuery`, `DateRangeQuery`) for both standard and typed custom fields.
- [ ] Angular UI supports managing custom field schemas, editing contact standard + custom fields, and building typed segment rules.
