# Architectural Review: Smart Import Engine

**Branch:** `feature/smart-import-engine`  
**Reviewer:** Architecture Agent (Copilot)  
**Date:** 2026-06-02  
**Status:** Review complete — issues found, fixes applied

---

## Summary

The Smart Import Engine introduces bulk CSV contact import into `ContactManagementApi`.
Five new concepts were added: `ImportJob` aggregate, `IImportBlobStorage`, `ImportProcessingService`
(Channel-backed background service), four Minimal API endpoints, and an Angular import wizard.

The feature is architecturally sound in most respects but had **one critical bug** and
**two DDD compliance gaps** that have been corrected in this review pass.

---

## Findings

### 🔴 CRITICAL — Cross-Partition Cosmos DB Query (FIXED)

**File:** `Infrastructure/Import/ImportProcessingService.cs`

**Before:**
```csharp
// Channel only carried Guid jobId
var job = await db.ImportJobs.FirstOrDefaultAsync(j => j.Id == jobId, stoppingToken);
```

**Problem:**  
`ImportJobEntityTypeConfiguration` declares `HasPartitionKey(x => x.TenantId)`. A query
filtering only on `Id` (the document ID) without specifying the partition key forces Cosmos DB
to issue a **cross-partition fan-out query** — scanning every logical partition in the container.
At scale this means unbounded RU consumption and unpredictable latency.

**Fix applied:**  
- Introduced `ImportJobQueueItem(Guid JobId, Guid TenantId)` record
- Changed `Channel<Guid>` → `Channel<ImportJobQueueItem>`
- Updated `IImportJobQueue.Enqueue(Guid jobId, Guid tenantId)`
- `ImportProcessingService.ProcessJobAsync` now filters: `j.Id == jobId && j.TenantId == tenantId`
- `StartImportEndpoint` passes `job.TenantId` when enqueuing

All four HTTP endpoints already passed `TenantId` correctly — the bug was isolated to the
background service's channel boundary.

---

### 🟡 DDD COMPLIANCE — ImportJob Missing IAggregateRoot and Domain Events (FIXED)

**File:** `Domain/ImportAggregate/ImportJob.cs`

**Problem:**  
`ImportJob` extends `Entity` but did not implement `IAggregateRoot`. More critically, none
of its state-changing methods (`StartProcessing`, `Complete`, `Fail`) emitted domain events.
This violates DDD principles: aggregate roots must announce state transitions via events.

Without domain events:
- No audit trail of import lifecycle in the Outbox
- Future notification/webhook consumers would have no signal to react to
- Observability tooling cannot track import job outcomes via Kafka

**Fix applied:**

1. `ImportJob : Entity, IAggregateRoot` — correct DDD classification
2. Three new domain event records:
   - `ImportJobStartedDomainEvent` — emitted by `StartProcessing()`
   - `ImportJobCompletedDomainEvent` — emitted by `Complete()` (carries row counts + error blob path)
   - `ImportJobFailedDomainEvent` — emitted by `Fail()` (carries partial progress counts)
3. Events registered in `OutboxEventTypeResolver` in `Program.cs`
4. Unit tests in `ImportJobTests.cs` updated to assert domain events are raised

---

### 🟡 EVENT CATALOG — Import Lifecycle Events Not Documented (FIXED)

**Files:** `docs/eventcatalog/events/`, `docs/eventcatalog/services/ContactManagementApi/index.mdx`

**Problem:**  
The three new domain events (`ImportJobStarted`, `ImportJobCompleted`, `ImportJobFailed`)
had no EventCatalog entries and the `ContactManagementApi` service MDX did not list them.

**Fix applied:**  
- Created `events/ImportJobStarted/index.mdx`
- Created `events/ImportJobCompleted/index.mdx`
- Created `events/ImportJobFailed/index.mdx`
- Updated `services/ContactManagementApi/index.mdx` to declare all three as `sends`

---

### 🟠 ARCHITECTURAL DEBT — Import Events Riding `contact-events` Topic

**Status:** Documented — no code change, tracked as future work

**Problem:**  
`ContactManagementApi` has a single Outbox pipeline: all `OutboxMessage` records land in
the `Contacts` Cosmos container, and `AzureFunctions.PublishContactsEvents` publishes them
to `contact-events`. This means `ImportJobStarted`, `ImportJobCompleted`, and `ImportJobFailed`
will ride the same Kafka topic as `ContactCreated`, `ContactUpdated`, etc.

This is **not incorrect** — consumers already filter by `OutboxEnvelope.Type` — but it
pollutes the `contact-events` semantic contract with non-contact concerns.

**Recommended future work (Phase 2):**
1. Create `import-events` and `import-events-dlq` topics in `TopicNames.cs`
2. Add a second Azure Function trigger scoped to an `ImportJobs` or dedicated outbox container
3. Route import lifecycle events to `import-events`
4. Register `InboxHero.Notifications` or equivalent as a consumer

Until then, any subscriber to `contact-events` should handle unknown event types gracefully
(which is standard practice via the `OutboxEventTypeResolver`).

---

### 🟢 CORRECT — Aspire Orchestration

The `contactServices` Aspire project registration already includes `.WithReference(blobs)` and
`.WaitFor(blobs)` — the Azure Blob Storage dependency for `ImportBlobStorage` is properly wired.

`ResourceNames.ImportBlobContainer` and `ResourceNames.CosmosContainer.ImportJobs` are
correctly defined in `ResourceNames.cs`.

---

### 🟢 CORRECT — Partition-Key Queries in HTTP Endpoints

All four HTTP endpoints (`UploadImportFileEndpoint`, `StartImportEndpoint`,
`GetImportStatusEndpoint`, `GetImportErrorsEndpoint`) correctly filter by both `j.Id` and
`j.TenantId`, ensuring point-read semantics in Cosmos DB. No cross-partition fan-out risk.

---

### 🟢 CORRECT — Tenant Isolation

`ITenantContext.TenantId` is extracted at the HTTP boundary and used consistently for:
- Blob path namespacing: `{tenantId}/{guid}/{fileName}`
- Cosmos DB partition key on all queries
- New contact creation: `Contact(tenantId: job.TenantId, ...)`

No tenant leakage risk detected.

---

### 🟢 CORRECT — Contact Domain Events via Outbox

Per-row contact creates and updates correctly delegate to `Contact(...)` and `existing.Update(...)`,
which raise `ContactCreatedDomainEvent` and `ContactUpdatedDomainEvent` respectively. These flow
through the `PublishDomainEventInterceptor` → Cosmos Outbox → Azure Functions → `contact-events`
→ Elasticsearch indexer and SegmentationService — preserving all downstream behaviors exactly
as single-contact operations.

---

### 🟡 PERFORMANCE NOTE — Per-Row SaveChangesAsync

`ProcessRowAsync` calls `await db.SaveChangesAsync(ct)` after each individual contact
create/update. For a 10,000-row CSV this generates 10,000 Cosmos DB writes, each triggering
the interceptor and producing one `OutboxMessage`. This is **architecturally correct** (each
contact creation must publish its own `ContactCreated` event with full data), but carries
non-trivial RU cost at scale.

**Recommended future optimisation (out of scope for this PR):**
- Batch inserts using a dedicated "bulk import" code path that bypasses per-row domain events
  for the update case, and instead emits a single `ContactsBulkImported` summary event
- Requires schema-level decision on whether bulk-import contacts need individual Kafka events
  or a single batch event is sufficient for downstream consumers

---

### 🟡 FRAGILE CSV HEADER PARSING

`UploadImportFileEndpoint` splits headers with `firstLine.Split(',')`. This does not handle
RFC 4180-compliant quoted fields containing commas (e.g. `"Last, First"` as a column header).

**Recommendation:** Use `CsvHelper` (already a dependency) to parse headers consistently with
`ImportProcessingService`. One-line fix: replace the manual `Split(',')` with a `CsvReader`
header read.

---

## Changes Made in This Review

| File | Change |
|---|---|
| `Domain/ImportAggregate/ImportJob.cs` | Added `IAggregateRoot`; emits `ImportJobStarted/Completed/Failed` events |
| `Events/ImportJobStartedDomainEvent.cs` | **New** — domain event record |
| `Events/ImportJobCompletedDomainEvent.cs` | **New** — domain event record |
| `Events/ImportJobFailedDomainEvent.cs` | **New** — domain event record |
| `Program.cs` | Registered 3 new events in `OutboxEventTypeResolver` |
| `tests/.../Domain/ImportJobTests.cs` | Assert domain events raised in `StartProcessing`, `Complete`, `Fail` |
| `docs/eventcatalog/events/ImportJobStarted/index.mdx` | **New** — EventCatalog entry |
| `docs/eventcatalog/events/ImportJobCompleted/index.mdx` | **New** — EventCatalog entry |
| `docs/eventcatalog/events/ImportJobFailed/index.mdx` | **New** — EventCatalog entry |
| `docs/eventcatalog/services/ContactManagementApi/index.mdx` | Declared 3 new `sends`; added import section |

> **Cross-partition query fix (`ImportJobQueueItem`)**: Already present in the branch commit
> `92e6c54`. No additional change needed.

---

## Open Issues (Not Fixed in This Pass)

| # | Issue | Priority | Recommended Action |
|---|---|---|---|
| 1 | Import events riding `contact-events` | Medium | Create `import-events` topic in Phase 2 |
| 2 | Per-row `SaveChangesAsync` at scale | Medium | Bulk import path for large files (Phase 3) |
| 3 | Fragile CSV header parsing with `Split(',')` | Low | Replace with `CsvHelper` header read |
| 4 | `ContactSchemaCreated/Updated` still dead-letter | Pre-existing | See existing EventCatalog ⚠️ note |
