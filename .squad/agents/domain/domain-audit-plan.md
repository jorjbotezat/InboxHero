# Domain Audit Plan — InboxHero
*Produced by Domain Modeling Agent, 2026-04-19*

## Executive Summary

Overall domain health is **mixed** across InboxHero's 8 microservices. TenantManagementService, ContactManagementApi, EmailTemplateService, and CampaignService have solid, well-encapsulated domain models following DDD best practices. However, AnalyticsService and EngagementProjectionService contain anemic domain models with public setters and no encapsulation. SegmentationService is missing IAggregateRoot on its aggregate, and EmailSendingService has no domain layer at all (actor messages are not domain entities). Infrastructure concerns are properly isolated, but several services need domain event additions, invariant enforcement, and value object extraction.

## Service-by-Service Findings

### ContactManagementApi
**Domain Health:** 🟢 Good  
**Files found:**
- `Domain/ContactAggregate/Contact.cs` — aggregate root
- `Domain/ContactAggregate/EmailAddress.cs` — value object
- `Events/ContactCreatedDomainEvent.cs` — domain event
- `Events/ContactUpdatedDomainEvent.cs` — domain event
- `Events/ContactDeletedDomainEvent.cs` — domain event

**Issues:**
- None — this is exemplary domain modeling

**Strengths:**
- ✅ `Contact` properly extends `AuditableEntity` and implements `IAggregateRoot`
- ✅ All properties have `private set` (Email is get-only, correctly)
- ✅ `EmailAddress` is a proper value object extending `ValueObject` with validation
- ✅ Domain events raised in constructor (`ContactCreatedDomainEvent`) and mutation methods (`Update()` raises `ContactUpdatedDomainEvent`)
- ✅ No infrastructure dependencies in domain layer
- ✅ Uses `Guid.CreateVersion7()` via inheritance from `Entity`
- ✅ Domain events are `sealed record` types

**Recommended changes:**
- None — keep this as the reference implementation

---

### TenantManagementService
**Domain Health:** 🟢 Good  
**Files found:**
- `Domain/Tenant.cs` — aggregate root
- `Domain/TenantMembership.cs` — child entity
- `Domain/Invitation.cs` — aggregate root (separate)
- `Domain/Events/TenantCreatedDomainEvent.cs` — domain event

**Issues:**
- TenantMembership and Invitation are missing domain events for key state transitions
- Invitation is not extending Entity/AuditableEntity (missing TenantId and audit trail)
- TenantMembership is not extending Entity (but this might be intentional as a child entity)

**Strengths:**
- ✅ `Tenant` properly extends `AuditableEntity` and implements `IAggregateRoot`
- ✅ Aggregate boundary correctly enforced — memberships added via `Tenant.AddMembership()`, not directly
- ✅ Private backing field `_memberships` with `IReadOnlyList<TenantMembership>` exposure
- ✅ Static factory method `Tenant.Create()` with caller-supplied Id (for Keycloak group sync)
- ✅ Domain invariants enforced (`ArgumentException.ThrowIfNullOrWhiteSpace`)
- ✅ `Invitation` has strong invariant enforcement in `Accept()` and `Revoke()` methods
- ✅ All mutation methods are domain methods (not property setters)
- ✅ `TenantCreatedDomainEvent` raised in factory method

**Recommended changes:**
- [ ] Add `InvitationAcceptedDomainEvent` raised in `Invitation.Accept()`
- [ ] Add `InvitationRevokedDomainEvent` raised in `Invitation.Revoke()`
- [ ] Consider making `Invitation` extend `AuditableEntity` for audit trail and to gain `TenantId` (currently duplicating Entity's concerns manually)
- [ ] Add `MembershipAddedDomainEvent` raised in `Tenant.AddMembership()` (if cross-service coordination needed)
- [ ] Add `MembershipRolesUpdatedDomainEvent` raised in `TenantMembership.UpdateRoles()`

---

### CampaignService
**Domain Health:** 🟢 Good  
**Files found:**
- `Domain/Campaign.cs` — aggregate root
- `Domain/CampaignStatus.cs` — enum
- `Domain/CampaignDomainEvents.cs` — domain events (internal to service)

**Issues:**
- Redis cache key construction logic (`CacheContactsKey`, `CacheMetadataKey`, etc.) is domain logic leaking into infrastructure concerns
- `Starting()` method doesn't raise a domain event (but `Start()` does)
- `SetStats()` mutates state but doesn't raise a domain event or enforce LastModifiedAt update

**Strengths:**
- ✅ `Campaign` properly extends `AuditableEntity` and implements `IAggregateRoot`
- ✅ All properties have `private set`
- ✅ State transitions properly encapsulated (`Schedule()`, `Pause()`, `Resume()`, `Cancel()`, `Complete()`, `Start()`, `Failed()`)
- ✅ Invariants enforced (status checks before transitions, future scheduling validation)
- ✅ Domain events raised for all major transitions
- ✅ Domain events are `sealed record` types
- ✅ EF Core parameterless constructor is `private`
- ✅ Uses `CampaignStatus` enum instead of magic strings

**Recommended changes:**
- [ ] Move cache key construction logic out of the aggregate — these are infrastructure concerns. Consider a `CampaignCacheKeyBuilder` infrastructure service or extension methods on `Campaign`
- [ ] Add `CampaignStartingDomainEvent` raised in `Starting()` method (or remove the method and transition directly to Starting in `Schedule()`)
- [ ] Add `CampaignStatsUpdatedDomainEvent` raised in `SetStats()` and update `LastModifiedAt`
- [ ] Consider extracting `FromName + FromEmail` into a value object `EmailSender` (encodes "from" email address validation)
- [ ] Consider making `CampaignStatus` a property with private setter and only allow transitions via domain methods (it's already correct, just emphasizing)

---

### SegmentationService
**Domain Health:** 🟡 Needs work  
**Files found:**
- `Domain/Segment.cs` — aggregate root (missing IAggregateRoot marker!)
- `Domain/Criteria.cs` — value object (but not extending ValueObject)
- `Domain/CriteriaOperation.cs` — enum
- `Domain/SegmentOperation.cs` — enum
- `Domain/ISegmentSearchService.cs` — domain service interface
- `Domain/ValidCriteriaAttribute.cs` — validation attribute (infrastructure concern)
- `Events/SegmentDomainEvents.cs` — domain events

**Issues:**
- ❌ `Segment` extends `AuditableEntity` but does NOT implement `IAggregateRoot` — this is a critical omission
- ❌ `Criteria` is a domain concept but is a plain class (not `ValueObject`, not `readonly record struct`)
- ❌ `Criteria` has mutable `init` properties exposed publicly — should be immutable value object
- ❌ `ValidCriteriaAttribute` in Domain folder is a validation attribute (infrastructure/application concern) — should be in Features or Infrastructure
- `Segment.Update()` and `SetContactCount()` are `internal` — should these be public domain methods?
- `ISegmentSearchService` is in Domain folder — domain service interfaces are acceptable here, but implementation must stay in Infrastructure

**Strengths:**
- ✅ `Segment` has proper encapsulation (`private set` on properties)
- ✅ Domain events raised in constructor and mutation methods
- ✅ Domain events are `sealed record` types with convenience constructors
- ✅ Invariant checking in mutation methods (via domain service)
- ✅ Enums used instead of magic strings (`CriteriaOperation`, `SegmentOperation`)

**Recommended changes:**
- [ ] **CRITICAL:** Add `IAggregateRoot` marker to `Segment` class
- [ ] Convert `Criteria` to a `readonly record struct` or make it extend `ValueObject` for proper value semantics
- [ ] Make `Criteria` properties `get; init;` or make the entire type immutable
- [ ] Move `ValidCriteriaAttribute` to `Features/` or `Infrastructure/` (it's not domain logic)
- [ ] Consider making `Update()` and `SetContactCount()` public (if they're legitimate domain operations) or keep them `internal` and document why
- [ ] Add domain event for `SetContactCount()` if contact count is semantically important (`SegmentContactCountUpdatedDomainEvent`)

---

### EmailTemplateService
**Domain Health:** 🟢 Good  
**Files found:**
- `Domain/EmailTemplate.cs` — aggregate root
- `Domain/ITemplateStorageService.cs` — infrastructure interface (shouldn't be in Domain!)
- `Domain/IImageStorageService.cs` — infrastructure interface (shouldn't be in Domain!)
- `Domain/ImageInfo.cs` — DTO record
- `Domain/ImageStreamResult.cs` — DTO record
- `Events/EmailTemplateDomainEvents.cs` — domain events (5 events)

**Issues:**
- ❌ `ITemplateStorageService` and `IImageStorageService` are infrastructure interfaces — should be in `Infrastructure/` folder, not `Domain/`
- ❌ `ImageInfo` and `ImageStreamResult` are DTOs (data transfer objects), not domain concepts — should be in `Features/` or `Infrastructure/`
- `EmailTemplate` has blob path construction logic — borderline infrastructure concern (but acceptable as it's part of the entity's identity in storage)

**Strengths:**
- ✅ `EmailTemplate` properly extends `AuditableEntity` and implements `IAggregateRoot`
- ✅ All properties have `private set`
- ✅ Static factory methods (`CreateFromHtml()`, `CreateVisual()`) enforce creation invariants
- ✅ Domain methods for mutations (`UpdateMetadata()`, `Publish()`, `Unpublish()`, `Delete()`, `Restore()`)
- ✅ Domain events raised for all state transitions
- ✅ Private `SetName()` validation method encapsulates invariant
- ✅ EF Core constructor is `private`
- ✅ Uses boolean flags (`IsDraft`, `IsDeleted`) instead of status enum (acceptable design choice)

**Recommended changes:**
- [ ] Move `ITemplateStorageService` to `Infrastructure/` folder
- [ ] Move `IImageStorageService` to `Infrastructure/` folder
- [ ] Move `ImageInfo` and `ImageStreamResult` to `Features/Images/` or `Infrastructure/Storage/` (they're not domain concepts)
- [ ] Consider extracting blob path construction into a `TemplateBlobPathBuilder` value object or infrastructure service (optional — current design is acceptable)
- [ ] Consider value object for `Subject` if there are validation rules (e.g., max length, required format) — currently it's just a nullable string

---

### AnalyticsService
**Domain Health:** 🔴 Missing/Broken  
**Files found:**
- `Domain/AnalyticsEvent.cs` — anemic POCO with public setters
- `Domain/CampaignSnapshot.cs` — anemic POCO with public setters
- `Domain/CampaignRecipient.cs` — anemic POCO with public setters
- `Domain/CampaignLink.cs` — extends Entity, has proper encapsulation

**Issues:**
- ❌ `AnalyticsEvent` has ALL properties with `public set` — completely anemic, no encapsulation
- ❌ `CampaignSnapshot` has ALL properties with `public set` — completely anemic
- ❌ `CampaignRecipient` has ALL properties with `public set` — completely anemic
- ❌ None of these extend `Entity` or `AuditableEntity` (except `CampaignLink`)
- ❌ None of these implement `IAggregateRoot` (not clear if they should, but AnalyticsEvent likely should)
- ❌ No domain methods — all state mutations happen via property setters
- ❌ No domain events raised
- ❌ No invariant enforcement
- `CampaignLink` is the ONLY properly designed entity in this service

**Strengths:**
- ✅ `CampaignLink` extends `Entity` and has proper encapsulation
- ✅ `CampaignLink` enforces invariants in constructor (Id, TenantId, CampaignId cannot be empty, OriginalUrl required)
- ✅ `CampaignLink` has `private set` properties

**Analysis:**
AnalyticsService appears to be a read-heavy reporting/CQRS query service. The "domain" models here are likely projections or read models (PostgreSQL materialized view backing entities). If this is the case, they are NOT true domain entities and should be:
1. Moved to `Infrastructure/Persistence/ReadModels/` or similar
2. Or kept as DTOs in `Features/` query handlers
3. Or clearly documented as "read models" not "domain entities"

If AnalyticsEvent is meant to be an aggregate (event sourcing?), it needs complete redesign.

**Recommended changes:**
- [ ] **CRITICAL:** Determine if these are domain entities or read models/DTOs
- [ ] If read models: Move to `Infrastructure/ReadModels/` and rename to `*ReadModel` or `*Projection`
- [ ] If domain entities:
  - [ ] Make `AnalyticsEvent` extend `AuditableEntity` and implement `IAggregateRoot`
  - [ ] Change all `public set` to `private set` or `init`
  - [ ] Add factory methods or constructors to enforce invariants
  - [ ] Add domain methods for state mutations (e.g., `RecordEmailOpened()`, `RecordLinkClicked()`)
  - [ ] Raise domain events for significant state changes
  - [ ] Same treatment for `CampaignSnapshot` and `CampaignRecipient` if they're domain entities
- [ ] Keep `CampaignLink` as-is (it's correct)
- [ ] Consider adding `IAggregateRoot` to `CampaignLink` if it's the aggregate root for link tracking

---

### EngagementProjectionService
**Domain Health:** 🔴 Missing/Broken  
**Files found:**
- `Domain/CampaignEngagementDocument.cs` — simple record (Elasticsearch document)
- `Domain/ContactCampaignInteractionDocument.cs` — simple record (Elasticsearch document)
- `Domain/ContactLinkClickDocument.cs` — simple record (Elasticsearch document)

**Issues:**
- ❌ These are Elasticsearch index documents, NOT domain entities
- ❌ No domain behavior, no invariants, no domain methods
- ❌ No aggregate roots, no entities, no value objects
- ❌ No domain events

**Analysis:**
EngagementProjectionService is a CQRS projection service. It consumes Kafka events and projects them into Elasticsearch indexes for fast querying. The "Domain" folder is a misnomer — these are **infrastructure projection documents**, not domain entities.

**Strengths:**
- Records are immutable (`readonly record`) — correct for Elasticsearch documents

**Recommended changes:**
- [ ] **CRITICAL:** Rename `Domain/` folder to `Projections/` or `Documents/` or move to `Infrastructure/Elasticsearch/Documents/`
- [ ] These should NOT be in a Domain folder — they are infrastructure concerns
- [ ] Document clearly in code comments that these are Elasticsearch index documents, not domain entities
- [ ] If there IS a domain model for engagement (e.g., an `Engagement` aggregate), create it separately with proper DDD design
- [ ] Otherwise, acknowledge this service has no domain layer (pure projection service) — which is acceptable for a CQRS read-side service

---

### EmailSendingService
**Domain Health:** 🔴 Missing  
**Files found:**
- No `Domain/` folder
- Actor messages in `Actors/Messages/` (not domain entities)

**Issues:**
- ❌ No domain layer exists
- ❌ Actor messages (`SendEmail`, `EmailSendResult`, etc.) are DTOs/commands, not domain entities
- ❌ No aggregate roots, no entities, no value objects, no domain events
- ❌ No domain behavior encapsulated in domain objects

**Analysis:**
EmailSendingService uses Akka.NET actors for orchestration. The service is **purely infrastructure/application** — actors handle commands and coordinate SMTP sending. There is no business logic complex enough to warrant a domain model (actors ARE the model).

This is acceptable for a service whose only job is to:
1. Receive campaign start commands
2. Read contacts from Redis
3. Render templates
4. Send emails via SMTP
5. Report results

**Recommended changes:**
- [ ] Document in architecture docs that EmailSendingService has no domain layer (by design)
- [ ] If an `EmailMessage` aggregate emerges (e.g., tracking send attempts, retry logic, delivery status), create a Domain layer at that time
- [ ] Consider extracting `EmailAddress` value object (reuse from ContactManagementApi if shared) for email validation in actor messages
- [ ] For now, ACCEPT that this service is domain-free — not all services need a domain layer

---

## Shared Kernel Assessment

**Files reviewed:**
- `InboxHero.Shared.Kernel/SeedWork/Entity.cs`
- `InboxHero.Shared.Kernel/SeedWork/AuditableEntity.cs`
- `InboxHero.Shared.Kernel/SeedWork/ValueObject.cs`
- `InboxHero.Shared.Kernel/SeedWork/DomainEvent.cs`
- `InboxHero.Shared.Kernel/SeedWork/IAggregateRoot.cs`
- `InboxHero.Shared.Kernel/SeedWork/HasDomainEventsBase.cs`

**Findings:**

✅ **Entity base class is well-designed:**
- `TenantId` and `Id` properties with `Guid.CreateVersion7()` default
- `Type` property for polymorphic serialization
- Extends `HasDomainEventsBase` for domain event support
- No public setters — uses `init` for TenantId, allows derived classes to set Id

✅ **AuditableEntity is correct:**
- `CreatedAt`, `LastModifiedAt`, `Version` (Guid for optimistic concurrency)
- `Version` uses `Guid.CreateVersion7()` (as documented in history.md)

✅ **ValueObject abstract class is solid:**
- Abstract `GetEqualityComponents()` forces derived classes to define equality
- Correct equality and hash code implementations
- Operator overloads for `==` and `!=`

✅ **DomainEvent is minimal and correct:**
- `abstract record` — forces immutability in derived types
- `OccurredOn` timestamp with private setter

✅ **IAggregateRoot is a marker interface:**
- Empty interface — correct DDD pattern
- Used for EF Core configuration and repository filtering

✅ **HasDomainEventsBase is well-designed:**
- Private `List<DomainEvent>` backing field
- `IReadOnlyCollection<DomainEvent>` exposure
- `[NotMapped]` and `[JsonIgnore]` attributes prevent persistence/serialization
- `AddDomainEvent()`, `RemoveDomainEvent()`, `ClearDomainEvents()` methods

**Issues:**
- `ValueObject` is an abstract class, but the charter says value objects should be `readonly record struct`. The base class supports class-based value objects, not structs. This is acceptable — both patterns are valid. `EmailAddress` uses class-based inheritance, which is fine.

**Recommendations:**
- ✅ Shared Kernel is solid — no changes needed
- Document that value objects CAN use `readonly record struct` (for performance) OR extend `ValueObject` class (for inheritance and shared equality logic) — both are acceptable patterns

---

## Prioritized Change List

### Priority 1 — Critical (violates DDD encapsulation or core principles)

- [ ] **SegmentationService**: Add `IAggregateRoot` marker to `Segment` class — it IS an aggregate root but missing the marker interface
- [ ] **AnalyticsService**: Determine if `AnalyticsEvent`, `CampaignSnapshot`, `CampaignRecipient` are domain entities or read models. If domain entities, completely redesign with encapsulation, domain methods, and domain events. If read models, move out of Domain folder.
- [ ] **EngagementProjectionService**: Rename `Domain/` folder to `Projections/` or `Documents/` — these are NOT domain entities, they are Elasticsearch projection documents
- [ ] **EmailTemplateService**: Move `ITemplateStorageService`, `IImageStorageService`, `ImageInfo`, `ImageStreamResult` out of Domain folder into Infrastructure or Features

### Priority 2 — Important (missing domain events or value objects, invariant gaps)

- [ ] **TenantManagementService**: Add `InvitationAcceptedDomainEvent` and `InvitationRevokedDomainEvent` in `Invitation.Accept()` and `Revoke()` methods
- [ ] **TenantManagementService**: Consider making `Invitation` extend `AuditableEntity` to gain audit trail and TenantId
- [ ] **CampaignService**: Move cache key construction logic out of `Campaign` aggregate into infrastructure service or extension methods
- [ ] **CampaignService**: Add `CampaignStatsUpdatedDomainEvent` in `SetStats()` method and update `LastModifiedAt`
- [ ] **SegmentationService**: Convert `Criteria` to `readonly record struct` or make it extend `ValueObject` for proper value semantics and immutability
- [ ] **SegmentationService**: Move `ValidCriteriaAttribute` out of Domain folder (it's a validation infrastructure concern)
- [ ] **CampaignService**: Consider extracting `EmailSender` value object for FromName + FromEmail (encodes validation for "from" address)

### Priority 3 — Nice to have (conventions, naming, cleanup, optimizations)

- [ ] **TenantManagementService**: Add `MembershipAddedDomainEvent` in `Tenant.AddMembership()` if cross-service coordination is needed
- [ ] **TenantManagementService**: Add `MembershipRolesUpdatedDomainEvent` in `TenantMembership.UpdateRoles()` for audit trail
- [ ] **CampaignService**: Add `CampaignStartingDomainEvent` in `Starting()` method (or remove the method and transition directly)
- [ ] **SegmentationService**: Document why `Update()` and `SetContactCount()` are `internal` (or make them public if they're legitimate domain operations)
- [ ] **SegmentationService**: Add `SegmentContactCountUpdatedDomainEvent` if contact count changes are semantically significant
- [ ] **EmailTemplateService**: Consider extracting `Subject` into a value object if validation rules exist (optional — current design is fine)
- [ ] **EmailSendingService**: Document in architecture that this service intentionally has no domain layer
- [ ] **EmailSendingService**: Consider extracting `EmailAddress` value object (potentially shared from ContactManagementApi) for validation in actor messages

---

## What I Will NOT Change

### Things that look fine or are intentionally outside domain scope:

1. **ContactManagementApi** — exemplary domain model, zero changes needed. Use this as the reference implementation.

2. **TenantMembership not extending Entity** — This is acceptable. It's a child entity within the `Tenant` aggregate. It has its own Id but doesn't need to extend Entity because it's not independently accessed. The current design (plain class with navigation property to Tenant) is valid for child entities.

3. **EmailTemplate blob path construction** — While borderline infrastructure, the blob paths are intrinsic to the template's identity in storage. The current design (static factory methods on the entity) is acceptable. Moving this to a separate builder would add indirection without clear benefit.

4. **Campaign cache key properties** — While I flagged these as infrastructure leakage (Priority 2), they COULD be argued as domain logic (the campaign "knows" where its data lives in cache as part of its identity). This is a gray area. I recommend moving them, but it's not critical.

5. **CampaignStatus as enum instead of value object** — Enums are perfectly acceptable for status/state in DDD. No need to over-engineer with value objects when an enum is clear and type-safe.

6. **Criteria as class instead of record struct** — While I recommend making it immutable or a value object, the current design (class with init properties) is not broken. It works. This is an optimization, not a bug.

7. **Domain events using both inherited `OccurredOn` and explicit `OccurredOnUtc`** — Some events (ContactCreatedDomainEvent, etc.) have both. The explicit timestamp is for serialization/deserialization. This is acceptable duplication for Kafka event schemas.

8. **No domain exceptions** — The codebase uses shared exceptions (`ValidationException`, `BadRequestException`, `ConflictException`) instead of domain-specific exceptions. This is a pragmatic choice and acceptable. Domain-specific exceptions (e.g., `CampaignCannotBeScheduledException`) would be purer DDD but add verbosity.

9. **EmailSendingService lacking a domain layer** — This service is purely orchestration (Akka.NET actors). There's no complex business logic to model. Actors + infrastructure is sufficient. Not every service needs a domain layer.

10. **EngagementProjectionService lacking a domain layer** — This is a CQRS read-side projection service. It has no domain behavior, only event → index projections. The "Domain" folder is misnamed, but the service design itself is correct.

---

## Next Steps

**Immediate action (Priority 1):**
1. Fix `Segment` aggregate root marker
2. Resolve AnalyticsService domain vs. read model ambiguity
3. Rename EngagementProjectionService Domain folder
4. Move infrastructure interfaces/DTOs out of EmailTemplateService Domain folder

**Short-term (Priority 2):**
1. Add missing domain events in TenantManagementService and CampaignService
2. Refactor Criteria to be properly immutable
3. Extract value objects where business rules exist (EmailSender, potentially Subject)

**Long-term (Priority 3):**
1. Incrementally add domain events for audit trail across all services
2. Document architectural decisions (which services have domain layers, which don't, and why)
3. Establish value object extraction guidelines (when to use them vs. primitives)

**Architecture documentation needed:**
- Document that EngagementProjectionService and potentially AnalyticsService are CQRS read-side services without domain layers
- Document that EmailSendingService is an Akka.NET orchestration service without domain layer
- Document value object strategy (class-based inheritance vs. record structs)
- Document when to raise domain events (every state mutation? only aggregate-crossing events?)

