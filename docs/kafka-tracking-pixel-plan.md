# Real-Time Email Open & Link Click Tracking Plan: Kafka + HybridCache

## 1. Why the Current Tracking Service Is a Bottleneck

In [`TrackOpenEndpoint.cs`](../src/Services/InboxHero.AnalyticsService/Features/Opens/TrackOpen/TrackOpenEndpoint.cs) and [`TrackClickEndpoint.cs`](../src/Services/InboxHero.AnalyticsService/Features/Links/TrackClick/TrackClickEndpoint.cs), look at what currently happens every single time a recipient opens an email or clicks a link:

```mermaid
sequenceDiagram
    autonumber
    participant User as Recipient Browser / Email Client
    participant API as TrackOpen / TrackClick HTTP Thread
    participant PG as PostgreSQL (AnalyticsDb)
    participant Outbox as Outbox Polling Worker
    participant Kafka as Kafka (analytics-events)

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

## 2. The Solution: Kafka + `HybridCache`

Instead of creating new external emulator dependencies, we use **Kafka** (which is already configured and running in Aspire) together with .NET 11 **`HybridCache`** (L1 In-Memory RAM + L2 Redis).

```mermaid
sequenceDiagram
    autonumber
    participant Client as Recipient HTTP / Simulation
    participant API as TrackOpen / TrackClick
    participant Cache as HybridCache (L1 RAM + L2 Redis)
    participant Producer as Kafka Producer (analytics-events)
    participant Consumer as BatchAnalyticsEventsConsumer
    participant PG as PostgreSQL (AnalyticsEvents)
    participant ES as Elasticsearch (EngagementProjection)

    Client->>API: GET /t/o/{campaignId}/{contactId}?sig=...
    API->>Cache: GetCampaignTenantIdAsync(campaignId) (L1 RAM hit: ~0.01ms, 0 SQL)
    API->>Producer: ProduceAsync(AnalyticsEventIngested) (In-Memory Buffer)
    API-->>Client: Return 1x1 GIF / 302 Redirect immediately (< 1ms, 0 SQL queries!)
    Producer->>Consumer: Kafka Partition Stream Batch (e.g., 500 events)
    Consumer->>PG: 1 Bulk SQL INSERT (500 rows in 1 query)
    Consumer->>ES: Batch Indexing into Elasticsearch
```

### How Each Piece Works:
1. **`HybridCache` (Zero-SQL Lookups)**:
   - The first time someone opens an email for `campaignId`, `HybridCache` fetches `TenantId` from PostgreSQL and stores it in **L2 Redis** and **L1 In-Memory RAM**.
   - The next 99,999 opens for that campaign read `TenantId` (and link `OriginalUrl`) straight from L1 RAM in nanoseconds—**zero SQL `SELECT` queries**.
2. **`Confluent.Kafka` Producer (Zero-Wait Ingestion)**:
   - Instead of waiting for a database `INSERT`, the HTTP endpoint drops the `AnalyticsEventIngested` event into Kafka's asynchronous in-memory producer buffer and returns the 1×1 GIF or 302 Redirect immediately.
   - The producer automatically groups events by `CampaignId` partition key and flushes in micro-batches to the existing Kafka cluster.
3. **`BatchAnalyticsEventsConsumer` (Bulk SQL & Projections)**:
   - Reads batches of events from Kafka (`analytics-events`).
   - Executes **one bulk SQL `INSERT INTO "AnalyticsEvents" ... ON CONFLICT ("Id") DO NOTHING`** (500 rows at once).
   - Forwards to `EngagementProjectionService` to update Elasticsearch projections in real time.
4. **Simulation Mode (Option B)**:
   - When campaigns run with `SimulateDelivery = true`, `SimulatedEngagementGenerator` bypasses HTTP networking and produces directly to Kafka via the unified tracking event publisher.
   - Under the hood, the entire stream ingestion, partition ordering, bulk SQL insertion, and Elasticsearch projection are exercised identically to real recipient traffic.

---

## 3. Proposed Changes

### Component 1: Packages & Caching (`Directory.Packages.props` & `InboxHero.AnalyticsService`)

#### [MODIFY] `Directory.Packages.props`
- Add `Microsoft.Extensions.Caching.Hybrid` (v11.0.0 or latest).

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/InboxHero.AnalyticsService.csproj`
- Add `<PackageReference Include="Microsoft.Extensions.Caching.Hybrid" />`.

---

### Component 2: `HybridCache` Metadata Lookup (`InboxHero.AnalyticsService`)

#### [NEW] `src/Services/InboxHero.AnalyticsService/Infrastructure/ITrackingMetadataCache.cs` & `TrackingMetadataCache.cs`
- Provides cached lookups for campaign metadata so tracking endpoints never execute SQL `SELECT` queries on the request thread:
  - `ValueTask<Guid> GetCampaignTenantIdAsync(Guid campaignId, CancellationToken ct)`
  - `ValueTask<CachedLinkInfo?> GetLinkInfoAsync(Guid linkId, CancellationToken ct)`
- Uses `HybridCache.GetOrCreateAsync` with:
  - L1 In-Memory Cache (duration: 30 minutes).
  - L2 Distributed Redis Cache (duration: 24 hours).

---

### Component 3: Kafka Tracking Event Publisher (`InboxHero.AnalyticsService`)

#### [NEW] `src/Services/InboxHero.AnalyticsService/Infrastructure/ITrackingEventPublisher.cs` & `KafkaTrackingEventPublisher.cs`
- Injects `IProducer<string, string>` configured with `TopicNames.AnalyticsEvents`.
- Partition key = `campaignId.ToString()` (preserves ordering per campaign).
- Non-blocking in-memory buffer enqueue:
  ```csharp
  public ValueTask EnqueueEventAsync(AnalyticsEventIngested evt, CancellationToken ct = default);
  ```

---

### Component 4: Fast Tracking Endpoints (`InboxHero.AnalyticsService`)

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/Features/Opens/TrackOpen/TrackOpenEndpoint.cs`
- Injects `ITrackingMetadataCache` and `ITrackingEventPublisher`.
- Validates signature with `TrackingUrlSigner`.
- Resolves `TenantId` via `trackingCache.GetCampaignTenantIdAsync(campaignId)`.
- Produces event via `trackingPublisher.EnqueueEventAsync(eventPayload)`.
- **Completely removes** `db.CampaignSnapshots` SQL query and `db.OutboxMessages.Add` + `db.SaveChangesAsync()`.
- Returns transparent 1×1 GIF immediately (< 1ms).

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/Features/Links/TrackClick/TrackClickEndpoint.cs`
- Injects `ITrackingMetadataCache` and `ITrackingEventPublisher`.
- Validates signature with `TrackingUrlSigner`.
- Resolves `OriginalUrl` and `TenantId` via `trackingCache.GetLinkInfoAsync(linkId)`.
- Produces event via `trackingPublisher.EnqueueEventAsync(eventPayload)`.
- **Completely removes** `db.CampaignLinks` SQL query and `db.OutboxMessages.Add` + `db.SaveChangesAsync()`.
- Returns `302 Redirect` to `OriginalUrl` immediately.

---

### Component 5: Simulation Mode Integration (`InboxHero.EmailSendingService`)

#### [MODIFY] `src/Services/InboxHero.EmailSendingService/Infrastructure/SimulatedEngagementGenerator.cs`
- In simulation mode, opens and clicks are generated with configured rates (`OpenRate: 0.35`, `ClickRate: 0.12`).
- Events flow into Kafka `analytics-events` keyed by `CampaignId`.
- Under the hood, `BatchAnalyticsEventsConsumer` handles both real tracking hits and simulated hits identically.

---

## 4. Verification Plan

### Automated Unit Tests
```powershell
dotnet test tests/Services/InboxHero.AnalyticsService.Tests/InboxHero.AnalyticsService.Tests.csproj
```
1. `TrackingMetadataCacheTests`:
   - Verifies `TenantId` and `LinkInfo` are fetched from database on cache miss and served from `HybridCache` on subsequent calls with 0 database queries.
2. `TrackOpenEndpointTests`:
   - Verifies signature verification.
   - Verifies metadata resolution via `ITrackingMetadataCache`.
   - Verifies event enqueueing to `ITrackingEventPublisher`.
   - Verifies `1x1 GIF` is returned without touching `AnalyticsDbContext`.
3. `TrackClickEndpointTests`:
   - Verifies signature verification.
   - Verifies metadata resolution via `ITrackingMetadataCache`.
   - Verifies event enqueueing to `ITrackingEventPublisher`.
   - Verifies `302 Redirect` to original URL is returned without touching `AnalyticsDbContext`.
4. `BatchAnalyticsEventsConsumerTests`:
   - Verifies micro-batched bulk SQL inserts into `AnalyticsEvents` table with `ON CONFLICT ("Id") DO NOTHING`.
