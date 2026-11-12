# Azure Event Hubs Emulator — Real-Time Email Open & Link Click Tracking Plan

## 1. Why the Current Tracking Service Is a Bottleneck

In [`TrackOpenEndpoint.cs`](../src/Services/InboxHero.AnalyticsService/Features/Opens/TrackOpen/TrackOpenEndpoint.cs) and [`TrackClickEndpoint.cs`](../src/Services/InboxHero.AnalyticsService/Features/Links/TrackClick/TrackClickEndpoint.cs), look at what currently happens every single time a recipient opens an email or clicks a link:

```mermaid
sequenceDiagram
    autonumber
    participant User as Recipient Browser / Email Client
    participant API as TrackOpen / TrackClick HTTP Thread
    participant PG as PostgreSQL (AnalyticsDb)
    participant Outbox as Outbox Polling Worker
    participant Kafka as Kafka (email-events)

    User->>API: GET /t/o/{campaignId}/{contactId}?sig=...
    API->>PG: SELECT "TenantId" FROM "CampaignSnapshots" WHERE ...
    PG-->>API: TenantId
    API->>PG: INSERT INTO "OutboxMessages" (1 row transaction!)
    PG-->>API: Commit
    API-->>User: Return 1x1 GIF (or 302 Redirect)
    Outbox->>PG: SELECT * FROM "OutboxMessages" WHERE ProcessedAt IS NULL
    Outbox->>Kafka: Produce AnalyticsEventIngested
    Outbox->>PG: UPDATE "OutboxMessages" SET ProcessedAt = NOW()
    Kafka->>PG: BatchAnalyticsEventsConsumer -> INSERT INTO "AnalyticsEvents"
```

### The 3 Problems with the Current Approach:
1. **Database Hammering on the HTTP Thread**: If 10,000 recipients open an email at the same time, the HTTP endpoints execute **10,000 synchronous `SELECT` queries** and **10,000 individual `INSERT INTO OutboxMessages` transactions** before returning the 1×1 GIF or 302 Redirect.
2. **Misuse of the Transactional Outbox Pattern**: The Outbox pattern exists to guarantee atomicity when you update a *domain entity* (e.g., `UPDATE Campaigns`) and publish an event in the same DB transaction. Here, `TrackOpenEndpoint` does **not** update any domain table—it only inserts into `OutboxMessages`, just so another background thread can read it out of PostgreSQL, send it to a broker, and insert it *back* into the **exact same PostgreSQL database** (`AnalyticsEvents`)!
3. **3,000+ SQL Queries Instead of 2**: For 1,000 email opens, PostgreSQL currently executes ~3,002 statements (`1,000 SELECTs` + `1,000 Outbox INSERTs` + `1,000 Outbox UPDATEs` + `2 Batch INSERTs`).

---

## 2. How Azure Event Hubs Emulator + `HybridCache` Works

**Azure Event Hubs** is a high-throughput telemetry ingestion stream designed to sit in front of databases and absorb tens of thousands of tiny HTTP tracking hits per second without touching SQL on the request thread.

```mermaid
sequenceDiagram
    autonumber
    participant User as Recipient Browser / Email Client
    participant API as TrackOpen / TrackClick HTTP Thread
    participant Cache as HybridCache (L1 RAM + L2 Redis)
    participant Producer as EventHubBufferedProducerClient
    participant EH as Azure Event Hubs Emulator
    participant Consumer as EventHubAnalyticsConsumer
    participant Azurite as Azurite Blob Storage (Checkpoints)
    participant PG as PostgreSQL (AnalyticsEvents)

    User->>API: GET /t/o/{campaignId}/{contactId}?sig=...
    API->>Cache: GetCampaignTenantIdAsync(campaignId) (L1 RAM hit: ~0.01ms)
    API->>Producer: EnqueueEventAsync(AnalyticsEventIngested) (In-Memory Buffer)
    API-->>User: Return 1x1 GIF / 302 Redirect immediately (< 1ms, 0 SQL queries!)
    Producer->>EH: Background AMQP Batch Flush (up to 500 events/batch)
    EH->>Consumer: Stream Partition Batch
    Consumer->>PG: 1 Bulk INSERT INTO "AnalyticsEvents" (500 rows at once!)
    Consumer->>Azurite: UpdateCheckpointAsync (save partition offset in Blob Storage)
```

### How Each Piece Works:
1. **`HybridCache` (Zero-SQL Lookups)**:
   - The first time someone opens an email for `campaignId`, `HybridCache` fetches `TenantId` from PostgreSQL and stores it in **L2 Redis** and **L1 In-Memory RAM**.
   - The next 99,999 opens for that campaign read `TenantId` (and link `OriginalUrl`) straight from L1 RAM in nanoseconds—**zero SQL `SELECT` queries**.
2. **`EventHubBufferedProducerClient` (Zero-Wait Ingestion)**:
   - Instead of waiting for a database `INSERT`, the HTTP endpoint drops the `AnalyticsEventIngested` event into `EventHubBufferedProducerClient`'s in-memory buffer and returns the 1×1 GIF or 302 Redirect immediately.
   - The buffered producer automatically packs individual opens/clicks into compressed AMQP batches and sends them to the **Azure Event Hubs Emulator**.
3. **Azure Event Hubs Emulator + Azurite Checkpointing**:
   - Event Hubs divides the stream into **Partitions**.
   - The consumer reads batches of events from the partitions, performs **one bulk SQL `INSERT INTO "AnalyticsEvents"`** (and forwards to Elasticsearch projection), and saves its reading position (**Checkpoint**) as a blob inside your existing **Azurite Blob Storage Emulator**.
   - **Result for 1,000 email opens**: **3,002 SQL queries drop to just 2 bulk SQL queries!**

---

## 3. Proposed Changes

### Component 1: Aspire Orchestration (`InboxHero.AppHost` & `InboxHero.Shared.Aspire`)

#### [MODIFY] `Directory.Packages.props`
- Add `Aspire.Hosting.Azure.EventHubs`, `Aspire.Azure.Messaging.EventHubs`, and `Microsoft.Extensions.Caching.Hybrid`.

#### [MODIFY] `src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs`
- Add:
  - `EventHubs = "inboxhero-eventhubs"`
  - `TrackingEventHub = "tracking-telemetry"`
  - `TrackingCheckpointsBlob = "tracking-checkpoints"`

#### [MODIFY] `src/Aspire/InboxHero.AppHost/Program.cs`
- Provision the **Azure Event Hubs Emulator** and a checkpoint Blob container on the existing `storage` (Azurite) resource:
```csharp
var trackingCheckpoints = storage.AddBlobContainer(ResourceNames.TrackingCheckpointsBlob);

var eventHubs = builder.AddAzureEventHubs(ResourceNames.EventHubs)
    .RunAsEmulator(emulator => emulator.WithLifetime(ContainerLifetime.Persistent));

var trackingHub = eventHubs.AddHub(ResourceNames.TrackingEventHub);
```
- Wire `.WithReference(trackingHub).WithReference(trackingCheckpoints).WaitFor(eventHubs)` to `analyticsService`.

---

### Component 2: `HybridCache` Metadata Lookup (`InboxHero.AnalyticsService`)

#### [NEW] `src/Services/InboxHero.AnalyticsService/Infrastructure/TrackingMetadataCache.cs`
- Implements `ITrackingMetadataCache` using `HybridCache`:
  - `ValueTask<Guid> GetCampaignTenantIdAsync(Guid campaignId, CancellationToken ct)`
  - `ValueTask<CachedLinkInfo?> GetLinkInfoAsync(Guid linkId, CancellationToken ct)`

---

### Component 3: Event Hubs Buffered Producer & Processor (`InboxHero.AnalyticsService`)

#### [NEW] `src/Services/InboxHero.AnalyticsService/Infrastructure/ITrackingEventPublisher.cs` & `EventHubTrackingEventPublisher.cs`
- Wraps `EventHubBufferedProducerClient` (partitioned by `CampaignId`) so `TrackOpenEndpoint` and `TrackClickEndpoint` can enqueue `AnalyticsEventIngested` in memory with sub-millisecond latency.

#### [NEW] `src/Services/InboxHero.AnalyticsService/Infrastructure/EventHubTrackingConsumer.cs`
- Background hosted service using `EventProcessorClient` (backed by `BlobContainerClient` on Azurite `tracking-checkpoints`) that:
  1. Collects batches of `AnalyticsEventIngested` events from the `tracking-telemetry` Event Hub.
  2. Bulk-inserts them into PostgreSQL `"AnalyticsEvents"` (`ON CONFLICT ("Id") DO NOTHING`).
  3. Publishes the batch to Kafka `email-events` so `EngagementProjectionService` updates Elasticsearch.
  4. Checkpoints the batch offset in Azurite Blob Storage.

---

### Component 4: Fast Tracking Endpoints (`InboxHero.AnalyticsService`)

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/Features/Opens/TrackOpen/TrackOpenEndpoint.cs`
- Replace `db.CampaignSnapshots` query with `trackingCache.GetCampaignTenantIdAsync(campaignId)`.
- Replace `db.OutboxMessages.Add` + `db.SaveChangesAsync()` with `await trackingPublisher.EnqueueAsync(eventPayload)`.

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/Features/Links/TrackClick/TrackClickEndpoint.cs`
- Replace `db.CampaignLinks` query with `trackingCache.GetLinkInfoAsync(linkId)`.
- Replace `db.OutboxMessages.Add` + `db.SaveChangesAsync()` with `await trackingPublisher.EnqueueAsync(eventPayload)`.

---

## 4. Verification Plan

### Automated Tests
```powershell
dotnet test tests/Services/InboxHero.AnalyticsService.Tests/InboxHero.AnalyticsService.Tests.csproj
```
- Unit tests verifying `TrackingMetadataCache` caches `TenantId` and `LinkInfo` via `HybridCache` without repeating DB queries.
- Unit tests verifying `TrackOpenEndpoint` and `TrackClickEndpoint` validate signatures, resolve metadata via `ITrackingMetadataCache`, enqueue `AnalyticsEventIngested` to `ITrackingEventPublisher`, and do **not** write to `db.OutboxMessages`.
- Unit tests verifying `EventHubTrackingConsumer` bulk-inserts batches into `AnalyticsEvents`.
