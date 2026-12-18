# ADR 0005: Real-Time Analytics, HMAC Tracking Security & Server-Sent Events (SSE)

- **Status**: Accepted
- **Date**: 2026-12-03
- **Services Affected**: `InboxHero.AnalyticsService`, `InboxHero.Shared`, `InboxHero.EmailSendingService`, `InboxHero.Web`

---

## 1. Context & Problem Statement

Email open and link-click tracking sit on the **public internet** and face a fundamentally different workload than authenticated dashboard APIs:

1. **Unauthenticated Public Exposure**: Email clients (Apple Mail, Gmail, Outlook) load tracking pixels (`GET /t/o/...`) and recipients click tracked links (`GET /t/c/...`) without JWTs or session cookies. Without cryptographic verification, an attacker could:
   - Forge arbitrary open/click counts by guessing or enumerating `campaignId` / `contactId` / `linkId` GUIDs.
   - Abuse click-redirect endpoints as an open redirect vector.
2. **Recipient Privacy (GDPR / PII Minimization)**: Recording raw recipient IP addresses in analytics tables creates unnecessary PII exposure.
3. **High-Throughput Burst Traffic**: When a campaign dispatches 100,000+ emails, thousands of tracking pixel loads and link clicks arrive within minutes. Querying PostgreSQL synchronously on every pixel/click request—or running EF Core single-row `INSERT`s—would exhaust database connections and spike redirect latency.
4. **Live Dashboard Updates Without Polling**: Marketers watching an active campaign send want live sent/failed/open/click counts and link breakdowns without hammering the database with per-second HTTP polling.

---

## 2. Decision & Architecture

InboxHero decouples **tracking ingestion** from **storage**, **aggregation**, and **dashboard streaming** across four layers:

1. **Stateless HMAC-SHA256 Request Verification & IP Hashing** at the public tracking edge.
2. **HybridCache Metadata Lookup + Non-Blocking Kafka Production** on the hot path.
3. **Micro-Batched Idempotent PostgreSQL Ingestion + Npgsql Binary `COPY`** for recipient snapshots, paired with non-blocking `CONCURRENTLY` materialized view refreshes.
4. **Bounded-Channel Fan-Out (`ChannelSubscriberHub<TKey, TItem>`) + Redis Pub/Sub Backplane (`RedisChannelBackplane<TKey, TItem>`) + Native ASP.NET Core SSE** (`TypedResults.ServerSentEvents`) with 1-second dirty-campaign coalescing.

```mermaid
flowchart LR
    EmailClient["Email Client or Browser"]
    TrackOpen["TrackOpenEndpoint (/t/o/...)"]
    TrackClick["TrackClickEndpoint (/t/c/...)"]
    Signer["TrackingUrlSigner (HMAC-SHA256)"]
    IpHash["IpHashHelper (HMAC-SHA256 IP Hash)"]
    Cache["TrackingMetadataCache (HybridCache + Redis)"]
    KafkaPub["KafkaTrackingEventPublisher (TopicNames.AnalyticsEvents)"]
    Kafka[("Kafka (analytics-events & email-events)")]
    Consumer["BatchAnalyticsEventsConsumer (500-msg / 100ms batch)"]
    PG[("PostgreSQL (AnalyticsEvents & Materialized Views)")]
    MV["MaterializedViewRefresher (CONCURRENTLY + Advisory Lock)"]
    Broadcaster["CampaignMetricsBroadcaster (1s PeriodicTimer)"]
    Hub["ChannelSubscriberHub (Bounded Channels)"]
    SSE["StreamCampaignMetricsEndpoint (SSE)"]

    EmailClient --> TrackOpen
    EmailClient --> TrackClick
    TrackOpen --> Signer
    TrackClick --> Signer
    TrackOpen --> IpHash
    TrackClick --> IpHash
    TrackOpen --> Cache
    TrackClick --> Cache
    TrackOpen --> KafkaPub
    TrackClick --> KafkaPub
    KafkaPub --> Kafka
    Kafka --> Consumer
    Consumer -->|"Multi-row INSERT ON CONFLICT DO NOTHING"| PG
    Consumer -->|"MarkDirty"| Broadcaster
    MV -->|"REFRESH CONCURRENTLY"| PG
    Broadcaster -->|"Query live aggregates"| PG
    Broadcaster -->|"Publish"| Hub
    Hub --> SSE
```

### Step-by-Step Walkthrough

#### A. Public Tracking Endpoints & Privacy Controls
- **HMAC Signature Verification ([TrackingUrlSigner.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/TrackingUrlSigner.cs))**:
  - Uses `Analytics:TrackingSignatureSecret` with `HMACSHA256` and URL-safe Base64 encoding to sign open payloads (`"{campaignId}:{contactId}"`) and click payloads (`"{linkId}:{campaignId}:{contactId}"`).
  - Verifies signatures with `CryptographicOperations.FixedTimeEquals` to prevent timing attacks.
  - **Fail-fast startup guard**: In non-development environments, if `Analytics:TrackingSignatureSecret` is missing, `TrackingUrlSigner` throws `InvalidOperationException` at startup rather than silently accepting unsigned tracking requests.
- **Open Tracking ([TrackOpenEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Opens/TrackOpen/TrackOpenEndpoint.cs))**:
  - Mapped anonymously at `GET /t/o/{campaignId:guid}/{contactId:guid}?sig=...`.
  - **Always returns a 1×1 transparent GIF** (`TrackingPixel`), even when `sig` is missing, invalid, or the campaign snapshot isn't found—preventing email clients and image proxies from aggressively retrying failed requests. Invalid signatures are logged and dropped before touching Kafka.
- **Click Tracking ([TrackClickEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Links/TrackClick/TrackClickEndpoint.cs))**:
  - Mapped anonymously at `GET /t/c/{linkId:guid}?cid={campaignId}&ctid={contactId}&sig=...`.
  - Immediately returns `400 BadRequest` if `sig` is empty or fails `VerifyClickSignature`.
  - Resolves `CachedLinkInfo` via `ITrackingMetadataCache` and verifies `link.CampaignId == campaignId` (returning `404 NotFound` on mismatch). Because the redirect target comes strictly from the persisted `CampaignLink.OriginalUrl` rather than a query parameter, open-redirect attacks are impossible.
  - Returns `302 Found` (`TypedResults.Redirect(link.OriginalUrl, permanent: false)`).
- **Privacy-Preserving IP Hashing ([IpHashHelper.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/IpHashHelper.cs))**:
  - Raw `RemoteIpAddress` strings are hashed via `HMACSHA256.HashData` using `Analytics:IpHashSecret` (`signer.IpHashKey`, with an unsalted `SHA-256` fallback in development when unconfigured) and formatted with `Convert.ToHexStringLower`. Raw recipient IP addresses are never written to Kafka or PostgreSQL.

#### B. Metadata Caching, Bulk Snapshot Copy & Micro-Batched Kafka Ingestion
- **Zero-DB-Hit Hot Path ([TrackingMetadataCache.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/TrackingMetadataCache.cs))**:
  - Uses ASP.NET Core `HybridCache` (`LocalCacheExpiration = 30 minutes`, `Expiration = 24 hours`) backed by Redis + in-process L1 memory.
  - Pre-warmed immediately when a campaign starts ([CampaignStartedDomainEventHandler.cs](../../src/Services/InboxHero.AnalyticsService/EventHandlers/CampaignStartedDomainEventHandler.cs)) so the very first open/click hits local RAM.
  - Explicitly evicts `Guid.Empty` / `null` lookups (`RemoveAsync`) to prevent negative caching if an event arrives right as a campaign snapshot is being committed.
- **Npgsql Binary `COPY` for Campaign Recipients ([CampaignStartedDomainEventHandler.cs](../../src/Services/InboxHero.AnalyticsService/EventHandlers/CampaignStartedDomainEventHandler.cs))**:
  - When a campaign starts, `CampaignLinks` and `CampaignSnapshot` are persisted first via EF Core (ensuring tracking links exist even if bulk recipient loading fails), and then recipients staged in Redis (`HashScan`, page size `500`) are streamed directly into PostgreSQL via `connection.BeginBinaryImportAsync("COPY \"CampaignRecipients\" (...) FROM STDIN (FORMAT BINARY)")`.
- **Non-Blocking Kafka Production ([KafkaTrackingEventPublisher.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/KafkaTrackingEventPublisher.cs))**:
  - Wraps `AnalyticsEventIngested` inside an `OutboxEnvelope` keyed by `CampaignId` (preserving per-campaign partition order).
  - Calls synchronous non-blocking `producer.Produce(...)` into librdkafka's memory buffer (`LingerMs = 5`, `BatchNumMessages = 1000`, `CompressionType.Lz4`). Only if `Local_QueueFull` occurs does it poll briefly (`MaxQueueFullRetries = 3`, `50ms`) and fall back to `await producer.ProduceAsync(...)`.
- **Micro-Batched Idempotent PostgreSQL Writes ([BatchAnalyticsEventsConsumer.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/BatchAnalyticsEventsConsumer.cs) & [BatchKafkaConsumerBase.cs](../../src/Shared/InboxHero.Shared/Kafka/BatchKafkaConsumerBase.cs))**:
  - Two hosted instances consume `TopicNames.EmailEvents` (`EmailSentEvent`, `EmailFailedEvent`, `CampaignEmailsCompletedEvent`) and `TopicNames.AnalyticsEvents` (`AnalyticsEventIngested`).
  - `BatchKafkaConsumerBase` collects up to `MaxBatchSize = 500` messages or a `100ms` (`0.1s`) batch window with `EnableAutoCommit = false`.
  - Deduplicates rows by deterministic `Id` inside the batch, then executes a single multi-row parameterized `INSERT INTO "AnalyticsEvents" ... ON CONFLICT ("Id") DO NOTHING;` statement.
  - Retries transient batch failures up to 3 times with jittered delay (`200–500ms`), then falls back to single-row insertion and forwards poison records to `{topicName}-dlq` before manually committing offsets.

#### C. Non-Blocking Materialized Views & SSE Live Dashboard Streaming
- **Precomputed Summaries ([AddMaterializedViews.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/Migrations/20260227184047_AddMaterializedViews.cs) & [MaterializedViewRefresher.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/MaterializedViewRefresher.cs))**:
  - `mv_campaign_summaries` (unique index on `CampaignId`) and `mv_campaign_link_summaries` (unique index on `(CampaignId, LinkId)`) pre-aggregate send/open/click totals and distinct contact counts.
  - `MaterializedViewRefreshService` refreshes both views every `30 seconds` via `REFRESH MATERIALIZED VIEW CONCURRENTLY`, using PostgreSQL session advisory locks (`pg_try_advisory_lock(7428193645129041)`) so multiple `AnalyticsService` replicas never contend on overlapping refreshes and read queries in `GetCampaignSummaryQueryHandler` never block.
  - On-demand refreshes (`RefreshAsync`, used before AI summary generation) enforce a `2-second` cooldown and a `5-second` lock wait timeout.
- **Bounded-Channel SSE Fan-Out ([ChannelSubscriberHub.cs](../../src/Shared/InboxHero.Shared/Realtime/ChannelSubscriberHub.cs) & [CampaignMetricsBroadcaster.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/CampaignMetricsBroadcaster.cs))**:
  - `BatchAnalyticsEventsConsumer` marks affected `(TenantId, CampaignId)` pairs dirty in `_dirtyCampaigns` (a `ConcurrentDictionary`).
  - Every `1000ms`, `CampaignMetricsBroadcaster` (`PeriodicTimer`) checks if any campaign-level (`capacity = 128`) or tenant-level (`capacity = 256`) SSE subscribers are connected via `HasSubscribers` (or if a Redis backplane is configured, so remote replicas still receive updates). If neither is true, it clears the dirty flag with **zero database queries**.
  - When subscribers exist, it removes the dirty key *before* running `QueryMetricsAsync` (so events arriving mid-query re-dirty the campaign for the next 1s tick) and pushes `CampaignLiveMetricsResponse` into each subscriber's bounded `Channel<T>` (`BoundedChannelFullMode.DropOldest`), preventing a slow browser tab from blocking other subscribers or leaking memory.
  - **Subscribe-Before-Snapshot Ordering ([StreamCampaignMetricsEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Summaries/StreamCampaignMetrics/StreamCampaignMetricsEndpoint.cs))**: `GET /analytics/campaigns/{campaignId:guid}/stream` subscribes to `ChannelSubscriberHub` **first**, then queries the initial snapshot, and then yields live ticks—guaranteeing zero missed updates during connection setup. Tenant-wide campaign progress streams via `GET /analytics/campaigns/stream` ([StreamTenantCampaignsEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Summaries/StreamTenantCampaigns/StreamTenantCampaignsEndpoint.cs)).

---

## 3. Trade-Offs & Alternatives Considered

| Choice | Alternative Considered | Why InboxHero Chose This & Caveats |
| --- | --- | --- |
| **Kafka + micro-batched `INSERT ... ON CONFLICT DO NOTHING`** | Direct PostgreSQL writes inside `/t/o` and `/t/c` handlers | Keeps pixel/redirect latency sub-millisecond and absorbs send-time spikes. *Caveat*: adds `~100ms` ingestion lag before events appear in PostgreSQL. |
| **PostgreSQL `CONCURRENTLY` materialized views (30s tick) + live `1s` SSE coalescing** | Trigger-maintained summary tables or querying raw `AnalyticsEvents` on every poll | Avoids write-amplification locks during high-volume `INSERT`s while still giving active viewers 1s live updates via `CampaignMetricsBroadcaster`. *Caveat*: REST `GetCampaignSummary` can lag up to 30s unless `BypassMaterializedView = true` or a manual refresh runs. |
| **Native ASP.NET Core SSE (`TypedResults.ServerSentEvents`) + `ChannelSubscriberHub` + `RedisChannelBackplane`** | SignalR (WebSockets + backplane) or client `setInterval` polling | Works over standard HTTP/1.1 & HTTP/2 through YARP without WebSocket upgrade complexity or sticky sessions for unidirectional server-to-client metrics. `ChannelSubscriberHub` delegates fan-out through `RedisChannelBackplane` (`inboxhero:analytics:campaign:*` / `inboxhero:analytics:tenant:*`) so SSE clients connected to any `AnalyticsService` replica receive live updates from whichever replica consumes the Kafka partition, falling back to local-only delivery if Redis is unconfigured or unavailable. |
| **Static `HMAC-SHA256` URL signatures + `IpHashHelper`** | Expiring JWTs in tracking links or storing raw client IPs | Links in emails must remain valid months after delivery; compact Base64Url HMACs fit cleanly in URLs without expiry churn, while keyed IP hashing preserves abuse/uniqueness correlation without storing raw PII. |

---

## 4. Key Code References

| Component | File |
| --- | --- |
| **Open & Click Tracking Endpoints** | [TrackOpenEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Opens/TrackOpen/TrackOpenEndpoint.cs), [TrackClickEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Links/TrackClick/TrackClickEndpoint.cs) |
| **HMAC Signing & IP Hashing** | [TrackingUrlSigner.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/TrackingUrlSigner.cs), [IpHashHelper.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/IpHashHelper.cs) |
| **HybridCache & Kafka Publisher** | [TrackingMetadataCache.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/TrackingMetadataCache.cs), [KafkaTrackingEventPublisher.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/KafkaTrackingEventPublisher.cs) |
| **Batch Kafka Consumer & Snapshot `COPY`** | [BatchKafkaConsumerBase.cs](../../src/Shared/InboxHero.Shared/Kafka/BatchKafkaConsumerBase.cs), [BatchAnalyticsEventsConsumer.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/BatchAnalyticsEventsConsumer.cs), [CampaignStartedDomainEventHandler.cs](../../src/Services/InboxHero.AnalyticsService/EventHandlers/CampaignStartedDomainEventHandler.cs) |
| **Materialized Views & Queries** | [AddMaterializedViews.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/Migrations/20260227184047_AddMaterializedViews.cs), [MaterializedViewRefresher.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/MaterializedViewRefresher.cs), [MaterializedViewRefreshService.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/MaterializedViewRefreshService.cs), [GetCampaignSummaryQuery.cs](../../src/Services/InboxHero.AnalyticsService/Features/Summaries/GetCampaignSummary/GetCampaignSummaryQuery.cs) |
| **SSE Fan-Out & Streaming Endpoints** | [ChannelSubscriberHub.cs](../../src/Shared/InboxHero.Shared/Realtime/ChannelSubscriberHub.cs), [CampaignMetricsBroadcaster.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/CampaignMetricsBroadcaster.cs), [StreamCampaignMetricsEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Summaries/StreamCampaignMetrics/StreamCampaignMetricsEndpoint.cs), [StreamTenantCampaignsEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Summaries/StreamTenantCampaigns/StreamTenantCampaignsEndpoint.cs) |
