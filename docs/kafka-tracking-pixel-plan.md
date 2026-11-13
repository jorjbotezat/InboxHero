# Real-Time Email Open & Link Click Tracking Plan: Kafka + HybridCache + gRPC Simulation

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

## 2. The Solution: Kafka + `HybridCache` + Multiplexed gRPC Simulation

We use **Kafka** (already running in Aspire), .NET 11 **`HybridCache`** (L1 In-Memory RAM + L2 Redis via `IDistributedCache`), and a **gRPC `TrackingSimulation` service** so that Simulation Mode exercises the exact same signature verification, `HybridCache` lookup, and Kafka ingestion pipeline in `AnalyticsService` without HTTP/1.1 socket exhaustion.

```mermaid
sequenceDiagram
    autonumber
    participant Client as Recipient HTTP (/t/o, /t/c)
    participant Sim as EmailSendingService (gRPC Simulation)
    participant Analytics as AnalyticsService (HTTP Endpoints & gRPC Service)
    participant Signer as TrackingUrlSigner (HMAC-SHA256)
    participant Cache as HybridCache (L1 RAM + L2 Redis)
    participant Producer as Kafka Producer (analytics-events)
    participant Consumer as BatchAnalyticsEventsConsumer
    participant PG as PostgreSQL (AnalyticsEvents)
    participant ES as Elasticsearch (EngagementProjection)

    alt Real Recipient HTTP Request
        Client->>Analytics: GET /t/o/{campaignId}/{contactId}?sig=...
    else Simulation Mode (Multiplexed HTTP/2 gRPC)
        Sim->>Analytics: gRPC TrackOpen(campaignId, contactId, sig, timestamp)
    end
    Analytics->>Signer: VerifyOpenSignature / VerifyClickSignature
    Analytics->>Cache: GetCampaignTenantIdAsync / GetLinkInfoAsync (L1 RAM: ~0.01ms, 0 SQL)
    Analytics->>Producer: EnqueueEventAsync(AnalyticsEventIngested) (In-Memory Buffer)
    Analytics-->>Client: Return 1x1 GIF / 302 Redirect (or gRPC Ack) (< 1ms, 0 SQL queries!)
    Producer->>Consumer: Kafka Partition Stream Batch (up to 500 events)
    Consumer->>PG: 1 Bulk SQL INSERT (500 rows in 1 query)
    Consumer->>ES: Batch Indexing into Elasticsearch
```

### How Each Piece Works:
1. **`HybridCache` (Zero-SQL Lookups + Pre-Warming)**:
   - Wired with both L1 In-Memory RAM (30m TTL) and L2 Redis (`IDistributedCache` via `Aspire.StackExchange.Redis.DistributedCaching`, 24h TTL).
   - **Pre-warmed on Campaign Start**: `CampaignStartedDomainEventHandler` pre-warms `TenantId` and `CachedLinkInfo` in `HybridCache` as soon as the campaign snapshot and links are saved, preventing race conditions when rapid simulation hits arrive.
   - **No Negative Caching**: Cache misses (`Guid.Empty` or `null`) are never cached for 24 hours.
2. **`Confluent.Kafka` Producer (Zero-Wait Ingestion)**:
   - Wraps `AnalyticsEventIngested` in `OutboxEnvelope` (`JsonSerializerDefaults.Web`) keyed by `CampaignId` and enqueues into Kafka's producer buffer (`TopicNames.AnalyticsEvents`).
   - Uses `Guid.CreateVersion7():N` in event IDs to prevent `DateTimeOffset.UtcNow.Ticks` collisions under high concurrency.
3. **`BatchAnalyticsEventsConsumer` (Bulk SQL & Projections)**:
   - Reads micro-batches of up to 500 events from `analytics-events` and executes **one bulk SQL `INSERT INTO "AnalyticsEvents" ... ON CONFLICT ("Id") DO NOTHING`**.
   - `BatchEngagementProjectionConsumer` in `EngagementProjectionService` consumes the same topic and bulk-indexes into Elasticsearch.
4. **gRPC Simulation Mode (End-to-End Under-the-Hood Verification)**:
   - In `EmailSendingService`, `SimulatedEngagementGenerator` no longer bypasses `AnalyticsService` by writing `AnalyticsEventIngested` directly to Kafka with pre-filled `TenantId`/`OriginalUrl`.
   - Instead, it computes the real HMAC signature using `TrackingUrlSigner` and sends a `TrackOpenRequest` / `TrackClickRequest` via gRPC (`tracking.proto`) to `AnalyticsService`.
   - `TrackingSimulationGrpcService` in `AnalyticsService` executes the **exact same flow** as `TrackOpenEndpoint` and `TrackClickEndpoint` (verifies HMAC &rarr; resolves `TenantId` and `OriginalUrl` from `HybridCache` &rarr; enqueues `AnalyticsEventIngested` to Kafka).
5. **Database Model Cleanup (`AnalyticsDbContext`)**:
   - Removes `OutboxMessages` from `AnalyticsDbContext`, drops `IOutboxDbContext`, removes `OutboxMessageEntityTypeConfiguration`, removes the unused `NpgsqlOutboxProcessor` and `SqlOutboxCleaner` background polling workers, and adds a migration to drop the `OutboxMessages` table.

---

## 3. Proposed Changes

### Component 1: Packages & Redis L2 Caching (`Directory.Packages.props` & Project Files)

#### [MODIFY] `Directory.Packages.props`
- Add `Microsoft.Extensions.Caching.Hybrid` (`10.4.0` / compatible with target framework) and `Aspire.StackExchange.Redis.DistributedCaching` (`13.6.4`).

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/InboxHero.AnalyticsService.csproj`
- Add `<PackageReference Include="Microsoft.Extensions.Caching.Hybrid" />` and `<PackageReference Include="Aspire.StackExchange.Redis.DistributedCaching" />`.
- Add `<Protobuf Include="Grpc\Protos\tracking.proto" GrpcServices="Server" />`.

#### [MODIFY] `src/Services/InboxHero.EmailSendingService/InboxHero.EmailSendingService.csproj`
- Add `<PackageReference Include="Google.Protobuf" />`, `<PackageReference Include="Grpc.Net.ClientFactory" />`, and `<PackageReference Include="Grpc.Tools" PrivateAssets="All" />`.
- Add `<Protobuf Include="..\InboxHero.AnalyticsService\Grpc\Protos\tracking.proto" GrpcServices="Client" Link="Grpc\Protos\tracking.proto" />`.

---

### Component 2: `HybridCache` Metadata Lookup & Pre-Warming (`InboxHero.AnalyticsService`)

#### [NEW] `src/Services/InboxHero.AnalyticsService/Infrastructure/ITrackingMetadataCache.cs` & `TrackingMetadataCache.cs`
- Defines `CachedLinkInfo(Guid LinkId, Guid CampaignId, Guid TenantId, string OriginalUrl)`.
- Implements `ITrackingMetadataCache`:
  - `ValueTask<Guid> GetCampaignTenantIdAsync(Guid campaignId, CancellationToken ct = default)`
  - `ValueTask<CachedLinkInfo?> GetLinkInfoAsync(Guid linkId, CancellationToken ct = default)`
  - `ValueTask SetCampaignTenantIdAsync(Guid campaignId, Guid tenantId, CancellationToken ct = default)`
  - `ValueTask SetLinkInfoAsync(CachedLinkInfo link, CancellationToken ct = default)`
- Ensures `Guid.Empty` / `null` DB results are not cached in `HybridCache` (prevents negative-caching race conditions).

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/EventHandlers/CampaignStartedDomainEventHandler.cs`
- Pre-warms `ITrackingMetadataCache` with the campaign's `TenantId` and all `CampaignLinks` immediately after saving the snapshot and links.

---

### Component 3: Kafka Tracking Event Publisher (`InboxHero.AnalyticsService`)

#### [NEW] `src/Services/InboxHero.AnalyticsService/Infrastructure/ITrackingEventPublisher.cs` & `KafkaTrackingEventPublisher.cs`
- Serializes `AnalyticsEventIngested` inside `OutboxEnvelope` (`JsonSerializerDefaults.Web`) and publishes to `TopicNames.AnalyticsEvents` with `Key = evt.CampaignId.ToString()`.

---

### Component 4: Fast Tracking Endpoints & gRPC Simulation Service (`InboxHero.AnalyticsService`)

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/Features/Opens/TrackOpen/TrackOpenEndpoint.cs`
- Injects `ITrackingMetadataCache` and `ITrackingEventPublisher` (removes `AnalyticsDbContext`).
- Verifies HMAC signature via `TrackingUrlSigner.VerifyOpenSignature`.
- Resolves `TenantId` via `trackingCache.GetCampaignTenantIdAsync(campaignId)`.
- Enqueues `AnalyticsEventIngested` (with collision-free ID `$"{campaignId}-{contactId}-EmailOpened-{Guid.CreateVersion7():N}"`) via `trackingPublisher.EnqueueEventAsync`.
- Returns 1×1 GIF immediately (< 1ms, 0 SQL queries).

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/Features/Links/TrackClick/TrackClickEndpoint.cs`
- Injects `ITrackingMetadataCache` and `ITrackingEventPublisher` (removes `AnalyticsDbContext`).
- Verifies HMAC signature via `TrackingUrlSigner.VerifyClickSignature`.
- Resolves `CachedLinkInfo` via `trackingCache.GetLinkInfoAsync(linkId)` and validates `link.CampaignId == campaignId`.
- Enqueues `AnalyticsEventIngested` (with collision-free ID `$"{campaignId}-{contactId}-LinkClicked-{linkId}-{Guid.CreateVersion7():N}"`) via `trackingPublisher.EnqueueEventAsync`.
- Returns `302 Redirect` to `link.OriginalUrl` immediately.

#### [NEW] `src/Services/InboxHero.AnalyticsService/Grpc/Protos/tracking.proto` & `src/Services/InboxHero.AnalyticsService/Grpc/Services/TrackingSimulationGrpcService.cs`
- Exposes `TrackOpen` and `TrackClick` gRPC methods on `AnalyticsService`.
- Executes the exact same HMAC verification, `ITrackingMetadataCache` lookup, `CampaignId` validation, and `ITrackingEventPublisher.EnqueueEventAsync` call as the HTTP endpoints, preserving the simulated timestamp and user agent.

---

### Component 5: Database Model & Program Cleanup (`InboxHero.AnalyticsService`)

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/Infrastructure/DbContexts/AnalyticsDbContext.cs`
- Remove `IOutboxDbContext` interface and `DbSet<OutboxMessage> OutboxMessages`.
- Delete `src/Services/InboxHero.AnalyticsService/Infrastructure/DbContexts/OutboxMessageEntityTypeConfiguration.cs`.
- Add EF Core migration `DropOutboxMessages` to drop the unused `"OutboxMessages"` table.

#### [MODIFY] `src/Services/InboxHero.AnalyticsService/Program.cs`
- Add `builder.AddRedisDistributedCache("redis")` and `builder.Services.AddHybridCache()`.
- Register `ITrackingMetadataCache` (`TrackingMetadataCache`) and `ITrackingEventPublisher` (`KafkaTrackingEventPublisher`).
- Map `app.MapGrpcService<TrackingSimulationGrpcService>()`.
- Remove `NpgsqlOutboxProcessor<AnalyticsDbContext>` and `SqlOutboxCleaner<AnalyticsDbContext>`.

---

### Component 6: Simulation Mode via gRPC (`InboxHero.EmailSendingService`)

#### [MODIFY] `src/Services/InboxHero.EmailSendingService/Infrastructure/SimulatedEngagementGenerator.cs`
- Injects `TrackingSimulation.TrackingSimulationClient` and `TrackingUrlSigner`.
- Computes real HMAC open/click signatures and calls `TrackOpenAsync` / `TrackClickAsync` on `AnalyticsService` via gRPC.

#### [MODIFY] `src/Services/InboxHero.EmailSendingService/Infrastructure/IEmailEventPublisher.cs` & `KafkaEmailEventPublisher.cs`
- Remove `PublishAnalyticsEventAsync` (since simulated engagement now routes through `AnalyticsService` via gRPC instead of bypassing directly to Kafka).

#### [MODIFY] `src/Services/InboxHero.EmailSendingService/Actors/CampaignCoordinatorActor.cs` & `Program.cs`
- Register `AddGrpcClient<TrackingSimulation.TrackingSimulationClient>` pointing to `https://{ResourceNames.Services.AnalyticsService}` and pass it along with `TrackingUrlSigner` to `SimulatedEngagementGenerator`.

---

## 4. Verification Plan

### Automated Unit Tests
```powershell
dotnet test InboxHero.sln
```
1. `TrackingMetadataCacheTests` (`InboxHero.AnalyticsService.Tests`):
   - Verifies `TenantId` and `CachedLinkInfo` are fetched from PostgreSQL on cache miss, cached in `HybridCache`, and served with 0 DB queries on subsequent hits.
   - Verifies missing snapshots/links (`Guid.Empty` / `null`) are not negatively cached.
2. `TrackOpenEndpointTests` & `TrackClickEndpointTests` (`InboxHero.AnalyticsService.Tests`):
   - Verifies HMAC signature validation, `ITrackingMetadataCache` resolution, cross-campaign `LinkId` validation, and `ITrackingEventPublisher` enqueueing without touching `AnalyticsDbContext`.
3. `TrackingSimulationGrpcServiceTests` (`InboxHero.AnalyticsService.Tests`):
   - Verifies gRPC `TrackOpen` and `TrackClick` verify HMAC signatures, resolve metadata from `ITrackingMetadataCache`, and enqueue `AnalyticsEventIngested` with the simulated timestamp.
4. `EmailSendingService.Tests`:
   - Updates `CampaignCoordinatorActorTests` / `EmailSenderActorTests` for the gRPC-backed `SimulatedEngagementGenerator`.
