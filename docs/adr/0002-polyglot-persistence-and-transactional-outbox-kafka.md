# ADR 0002: Polyglot Persistence and Transactional Outbox over Apache Kafka

- **Status:** Accepted
- **Date:** 2026-12-03
- **Services Affected:** `InboxHero.Shared`, `InboxHero.Shared.Kernel`, `InboxHero.Shared.Contracts`, `InboxHero.ContactManagementApi`, `InboxHero.SegmentationService`, `InboxHero.CampaignService`, `InboxHero.EmailTemplateService`, `InboxHero.AnalyticsService`, `InboxHero.TenantManagementService`, `InboxHero.TemplateCatalogService`, `InboxHero.EmailSendingService`, `InboxHero.EngagementProjectionService`, `InboxHero.AzureFunctions`, `InboxHero.CampaignService.AzureFunctions`

---

## 1. Context & Problem Statement

InboxHero's microservices span drastically different data access patterns:

- **Contacts & Segments** carry tenant-defined dynamic custom fields (`customFields`) and scale to 100k+ contacts per tenant with strict tenant partition isolation.
- **Campaigns, Email Templates, and Tenants/Invitations** require strong ACID transactions, unique constraints, foreign keys, and strict state-machine transitions.
- **Analytics & AI Column Mapping** require high-throughput append/aggregation (materialized views) and 768-dimensional vector similarity search (`pgvector`).
- **Template HTML/JSON, Exports, and CSV Import Staging** involve large payloads or ephemeral tabular staging rows that would bloat transactional databases.

Simultaneously, microservices must reliably publish domain events to **Apache Kafka** whenever state changes (e.g., syncing contacts to Elasticsearch, launching campaigns, updating analytics). Publishing directly to Kafka inside an HTTP handler introduces the classic **dual-write bug**: if the database commit succeeds and Kafka fails (or vice versa), services drift into permanent inconsistency.

---

## 2. Decision & Architecture

We adopt **polyglot persistence**—matching each microservice's datastore to its workload shape—paired with a **Transactional Outbox** pattern (`PublishDomainEventInterceptor` → `OutboxMessage` → Kafka + DLQ) tailored for both relational databases (SQL Server / PostgreSQL) and Cosmos DB (Change Feed Azure Functions).

### Polyglot Persistence Matrix

| Service | Primary Store(s) | Secondary / Purpose-Built Store(s) | Why This Engine Fits the Workload |
| :--- | :--- | :--- | :--- |
| **`ContactManagementApi`** | **Azure Cosmos DB** (`InboxHero.ContactsApi` / `Contacts`, partition key: `TenantId`) | **PostgreSQL `pgvector`** (`CsvColumnVectorDbContext` HNSW `vector(768)`), **Azure Table Storage** (`CsvImportJobs`, `CsvImportStaging`), **Azure Blob Storage** (CSV exports), **Elasticsearch** | Schema-flexible JSON contacts with arbitrary tenant custom fields partitioned by `TenantId`; `pgvector` HNSW cosine similarity learns CSV column mappings; Table Storage handles cheap ephemeral staging; ES handles fast queries/exports. |
| **`SegmentationService`** | **Azure Cosmos DB** (`InboxHero.Segmentation` / `Segments`, partition key: `TenantId`) | **Elasticsearch** (`contacts-*`, `campaign-engagements`), **Azure Blob Storage** (segment exports) | Recursive nested boolean `Criteria` trees serialize naturally as Cosmos documents partitioned by `TenantId`; ES evaluates criteria and streams 100k+ matches via PIT. |
| **`CampaignService`** | **SQL Server** (`CampaignDbContext`) | **Redis** (cached recipients Hash/Set, links, template, metadata) | Strict relational state transitions (`Draft` → `Scheduled` → `Starting` → `Running` → `Completed`/`Paused`/`Cancelled`/`Failed`) and transactional outbox. |
| **`EmailTemplateService`** | **SQL Server** (`EmailTemplateDbContext`) | **Azure Blob Storage** (`email-templates` container: `template.html`, `template.json`, `thumbnail.png`) | Relational metadata/versioning in SQL Server; large Unlayer HTML, JSON, and PNG thumbnails offloaded to Blob Storage via `AzureBlobTextStorageHelper`. |
| **`TenantManagementService`** | **SQL Server** (`TenantManagementDbContext`) | **Keycloak Admin API** | Strict ACID relational integrity for `Tenants`, unique `Invitations` tokens, and `(TenantId, UserId)` `TenantMemberships`. |
| **`AnalyticsService`** | **PostgreSQL** (`AnalyticsDbContext`) | **Redis** (tracking metadata cache & HybridCache), **Azure Blob Storage** (Excel exports) | High-volume time-series ingestion (`AnalyticsEvents`, `CampaignRecipients`), `REFRESH MATERIALIZED VIEW CONCURRENTLY` (`mv_campaign_summaries`, `mv_campaign_link_summaries`) coordinated by PostgreSQL advisory locks. |
| **`TemplateCatalogService`** | **PostgreSQL** (`TemplateCatalogDbContext`) | **Azure Blob Storage** (`AzureBlobCatalogStorage`) | Global starter template metadata with unique `Slug` index and offloaded HTML/design JSON blobs. |
| **`EmailSendingService`** | *Stateless (no primary DB)* | **Redis** (`RedisContactRepository`), **Azure App Configuration** | Reads campaign batches atomically from Redis Lua scripts and fetches dynamic rate/simulation flags from App Configuration. |
| **`EngagementProjectionService`** | *Stateless projection* | **Elasticsearch** (`campaign-engagements`, `contact-campaign-interactions`, `contact-link-clicks`) | Materializes high-volume Kafka open/click/delivery streams into ES read models. |

### Eliminating Dual-Writes: Two Transactional Outbox Paths

```mermaid
flowchart LR
    subgraph Domain["1. Atomic Save (EF Core DbContext)"]
        Entity["Entity.AddDomainEvent(evt)"] --> Save["dbContext.SaveChangesAsync()"]
        Save --> Interceptor["PublishDomainEventInterceptor (SavingChangesAsync)"]
        Interceptor --> Outbox["Add OutboxMessage (Processed = false)"]
    end

    subgraph RelationalPath["2A. Relational Outbox (SQL Server Active / PostgreSQL Shared Infra)"]
        SqlDb["SQL Server (UPDLOCK, ROWLOCK, READPAST)"] --> SqlProc["SqlOutboxProcessor (Campaign & EmailTemplate)"]
        PgDb["PostgreSQL (FOR UPDATE SKIP LOCKED)"] -.-> PgProc["NpgsqlOutboxProcessor (Shared Infra Ready)"]
        SqlProc -->|"OutboxEnvelope"| Kafka["Kafka Topics"]
        PgProc -.->|"OutboxEnvelope"| Kafka
        SqlProc -->|"Mark Processed = true"| Cleaner["SqlOutboxCleaner (90d TTL purge)"]
    end

    subgraph CosmosPath["2B. Cosmos DB Change Feed Outbox"]
        Cosmos["Cosmos Container (Contacts / Segments, partition: TenantId)"] -->|"CosmosDBTrigger"| AzFn["PublishContactsEvents / PublishSegmentEvents"]
        AzFn -->|"OutboxPublisher.PublishBatch"| Kafka
        AzFn -->|"CosmosDBOutput: Processed = true, ttl = 90d"| Cosmos
    end

    Outbox -.-> SqlDb
    Outbox -.-> PgDb
    Outbox -.-> Cosmos

    subgraph Consumers["3. Kafka Consumers & Dead-Letter Queues"]
        Kafka -->|"Single-Event Loop"| Handler["KafkaEventsHandler + OutboxEventTypeResolver + IdempotencyStore"]
        Kafka -->|"Micro-Batched (500 / 100ms)"| Batch["BatchKafkaConsumerBase (Analytics & ES Projection)"]
        Handler -->|"Retry >= 5"| DLQ["*-dlq Topic (x-original-topic, x-exception)"]
        Batch -->|"Deserialization / Poison Error"| DLQ
    end
```

### Step-by-Step Code Walkthrough

1. **Domain Event Capture (`PublishDomainEventInterceptor`):**
   - Domain aggregates inherit [`Entity.cs`](../../src/Shared/InboxHero.Shared.Kernel/SeedWork/Entity.cs) and queue events via `AddDomainEvent(...)`.
   - Every EF Core `DbContext` using the outbox attaches [`PublishDomainEventInterceptor.cs`](../../src/Shared/InboxHero.Shared/Ef/PublishDomainEventInterceptor.cs). Inside `SavingChangesAsync`, it scans `ChangeTracker.Entries<Entity>()` for pending `DomainEvents`, serializes each event into an [`OutboxMessage.cs`](../../src/Shared/InboxHero.Shared/Outbox/OutboxMessage.cs) (`Id`, `Type`, `Payload`, `OccurredOn`, `Processed = false`, `TenantId`), adds it to the same `DbContext` unit of work, and clears `Entity.DomainEvents`. Because both the entity change and the `OutboxMessage` are persisted in a single `SaveChangesAsync` call, the write is atomic.
2. **Relational Outbox Polling (`RelationalOutboxProcessorBase<TContext>`):**
   - [`CampaignDbContext.cs`](../../src/Services/InboxHero.CampaignService/Infrastructure/DbContexts/CampaignDbContext.cs) and [`EmailTemplateDbContext.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/DbContexts/EmailTemplateDbContext.cs) implement `IOutboxDbContext` and apply [`OutboxMessageEntitySqlTypeConfiguration.cs`](../../src/Shared/InboxHero.Shared/Outbox/OutboxMessageEntitySqlTypeConfiguration.cs), which creates a filtered covering index (`IX_OutboxMessages_Unprocessed_OccurredOn` where `Processed = 0`) for fast polling.
   - [`RelationalOutboxProcessorBase.cs`](../../src/Shared/InboxHero.Shared/Outbox/RelationalOutboxProcessorBase.cs) polls every 5 seconds (or immediately loops when a full batch of 50 is published) using [`OutboxProcessorHelpers.cs`](../../src/Shared/InboxHero.Shared/Outbox/OutboxProcessorHelpers.cs):
     - **SQL Server ([`SqlOutboxProcessor.cs`](../../src/Shared/InboxHero.Shared/Outbox/SqlOutboxProcessor.cs)):** Actively registered in `CampaignService` and `EmailTemplateService`; executes `SELECT TOP({0}) * FROM OutboxMessages WITH (UPDLOCK, ROWLOCK, READPAST) WHERE Processed = 0 ORDER BY OccurredOn` inside a transaction so concurrent replicas skip locked rows.
     - **PostgreSQL ([`NpgsqlOutboxProcessor.cs`](../../src/Shared/InboxHero.Shared/Outbox/NpgsqlOutboxProcessor.cs)):** Provided in `InboxHero.Shared` (`FOR UPDATE SKIP LOCKED` lock-free multi-instance claiming) as ready-made shared infrastructure for any PostgreSQL `DbContext` that adopts transactional outbox events (`AnalyticsService` currently publishes tracking telemetry directly via `KafkaTrackingEventPublisher`, and `TemplateCatalogService` emits no domain events).
   - Messages are wrapped in [`OutboxEnvelope.cs`](../../src/Shared/InboxHero.Shared.Contracts/Messaging/OutboxEnvelope.cs) (carrying `CorrelationId = Activity.Current?.Id`) with partition key `{TenantId}:{Id}` and flushed to Kafka before marking `Processed = true`, `ProcessedOn = DateTime.UtcNow`.
   - [`SqlOutboxCleaner.cs`](../../src/Shared/InboxHero.Shared/Outbox/SqlOutboxCleaner.cs) purges processed rows older than 90 days (`OutboxMessage.DefaultTtlSeconds`).
3. **Cosmos DB Change Feed Outbox (`InboxHero.AzureFunctions`):**
   - [`ContactManagementDbContext.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/DbContexts/ContactManagementDbContext.cs) and [`SegmentationServiceDbContext.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/DbContexts/SegmentationServiceDbContext.cs) apply [`OutboxMessageEntityCosmosDbTypeConfiguration.cs`](../../src/Shared/InboxHero.Shared/Outbox/OutboxMessageEntityCosmosDbTypeConfiguration.cs), storing `OutboxMessage` documents inside the *same* `Contacts` or `Segments` container partitioned by `TenantId` (`HasDefaultTimeToLive(-1)`).
   - [`PublishContactsEvents.cs`](../../src/Services/InboxHero.AzureFunctions/Functions/PublishContactsEvents.cs) and [`PublishSegmentEvents.cs`](../../src/Services/InboxHero.AzureFunctions/Functions/PublishSegmentEvents.cs) react to the Cosmos DB Change Feed (`[CosmosDBTrigger]` with `"leases"` container) and delegate to [`OutboxPublisher.cs`](../../src/Services/InboxHero.AzureFunctions/OutboxPublisher.cs).
   - `OutboxPublisher.PublishBatch` ignores documents where `Processed == true`, produces each `OutboxEnvelope` to `contact-events` or `segment-events`, and returns updated [`OutboxMessageDocument.cs`](../../src/Services/InboxHero.AzureFunctions/Models/OutboxMessageDocument.cs) records via `[CosmosDBOutput]` with `Processed = true` and `ttl = 7,776,000` (90 days), letting Cosmos DB automatically expire old outbox documents.
4. **Intentional Direct-Publish Exceptions & Scheduled Triggers:**
   - **`EmailSendingService`** ([`KafkaEmailEventPublisher.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/KafkaEmailEventPublisher.cs)) and **`AnalyticsService`** (`KafkaTrackingEventPublisher`) produce directly to `email-events` and `analytics-events` because `EmailSendingService` has no database and tracking/delivery telemetry favors high-throughput buffered batching (`LingerMs = 5`, `BatchNumMessages = 1000`, `CompressionType.Lz4`).
   - [`TriggerScheduledCampaigns.cs`](../../src/Services/InboxHero.CampaignService.AzureFunctions/TriggerScheduledCampaigns.cs) polls `CampaignService` via gRPC every minute and publishes `CampaignStartingDomainEvent` envelopes to `campaigns-events`.
5. **Kafka Topics, Consumers & Dead-Letter Queues:**
   - All topics and paired DLQs are centralized in [`TopicNames.cs`](../../src/Aspire/InboxHero.Shared.Aspire/TopicNames.cs): `contact-events` (`-dlq`), `contact-import-events` (`-dlq`), `segment-events` (`-dlq`), `template-events` (`-dlq`), `campaigns-events` (`-dlq`), `analytics-events` (`-dlq`), `email-events` (`-dlq`), plus `email-dead-letter`.
   - **Standard Event Consumers ([`KafkaEventsHandler.cs`](../../src/Shared/InboxHero.Shared/Kafka/KafkaEventsHandler.cs)):** Deserializes `OutboxEnvelope`, checks [`OutboxEventTypeResolver.cs`](../../src/Shared/InboxHero.Shared/Outbox/OutboxEventTypeResolver.cs) (silently skipping events the service does not subscribe to, such as self-echoed events), enforces in-memory deduplication via [`IdempotencyStore.cs`](../../src/Shared/InboxHero.Shared/Kafka/IdempotencyStore.cs) (30-minute TTL), dispatches via MediatR `IMediator.Send(...)`, and tracks per-offset failure attempts in memory up to `MaxAttempts = 5` before routing poison messages to `{topicName}-dlq` with `x-original-topic` and `x-exception` headers. *Known caveat:* on retryable failures (`attempts < MaxAttempts`), `KafkaEventsHandler` sleeps `200–600ms` and skips `consumer.Commit(cr)` without calling `consumer.Seek(...)`; because `Confluent.Kafka` advances its local fetch position on the next `Consume`, an uncommitted offset is only redelivered on consumer restart/rebalance and can be committed past if a later message in the same partition succeeds first.
   - **Micro-Batched High-Throughput Consumers ([`BatchKafkaConsumerBase.cs`](../../src/Shared/InboxHero.Shared/Kafka/BatchKafkaConsumerBase.cs)):** Used by `AnalyticsService` (`BatchAnalyticsEventsConsumer`) and `EngagementProjectionService` (`BatchEngagementProjectionConsumer`). Collects up to `MaxBatchSize = 500` records or a `100ms` window before processing in bulk (retrying transient batch DB failures up to 3 times before falling back to single-row processing and routing poison records to `{topicName}-dlq`) and manually committing `TopicPartitionOffset`s.

---

## 3. Trade-Offs & Alternatives Considered

| Choice | Alternative Considered | Rationale & Trade-Offs |
| :--- | :--- | :--- |
| **Polyglot Persistence (Cosmos + SQL Server + Postgres + Blob/Table)** | Single relational database (PostgreSQL only) for all 9 services | **Why chosen:** Matches each bounded context's invariants: Cosmos DB gives schema-less custom contact fields and partition-level scaling; SQL Server/Postgres provide ACID constraints, `pgvector` HNSW, and concurrent materialized views; Azurite/Blob keeps multi-MB HTML templates and exports out of DB transaction logs. **Caveat:** Higher operational footprint (3 DB engines + Azure Storage + Redis + ES) and multi-engine migration/backup tooling. |
| **EF Core Outbox + Change Feed / Polling** | Direct `IProducer.ProduceAsync` in MediatR handlers, or Debezium CDC across all DBs | **Why chosen:** Eliminates dual-write inconsistencies without introducing JVM/Debezium infrastructure; reuses existing EF Core `SaveChangesInterceptor` and Azure Functions Change Feed. **Caveat:** Relational polling (`5s` default) adds minor event propagation latency under low load, and at-least-once delivery requires idempotent consumers (`IdempotencyStore` / Painless upserts). |
| **Same-Container Outbox in Cosmos DB** | Separate `Outbox` Cosmos container | **Why chosen:** Putting `OutboxMessage` inside `Contacts`/`Segments` partitioned by `TenantId` lets EF Core write entity + outbox within the same logical partition, while Change Feed picks up new outbox docs reactively. **Caveat:** `PublishContactsEvents` / `PublishSegmentEvents` trigger on all container writes and filter out non-outbox or already-processed docs via `IsPublishable`. |

---

## 4. Key Code References

| Component | Purpose | File |
| :--- | :--- | :--- |
| Domain Event Interceptor | Converts `Entity.DomainEvents` into `OutboxMessage` inside `SaveChangesAsync` | [`PublishDomainEventInterceptor.cs`](../../src/Shared/InboxHero.Shared/Ef/PublishDomainEventInterceptor.cs), [`Entity.cs`](../../src/Shared/InboxHero.Shared.Kernel/SeedWork/Entity.cs) |
| Outbox Models & Configs | `OutboxMessage`, SQL covering indexes, Cosmos container config, `OutboxEnvelope` | [`OutboxMessage.cs`](../../src/Shared/InboxHero.Shared/Outbox/OutboxMessage.cs), [`OutboxMessageEntitySqlTypeConfiguration.cs`](../../src/Shared/InboxHero.Shared/Outbox/OutboxMessageEntitySqlTypeConfiguration.cs), [`OutboxMessageEntityCosmosDbTypeConfiguration.cs`](../../src/Shared/InboxHero.Shared/Outbox/OutboxMessageEntityCosmosDbTypeConfiguration.cs), [`OutboxEnvelope.cs`](../../src/Shared/InboxHero.Shared.Contracts/Messaging/OutboxEnvelope.cs) |
| Relational Outbox Processors | Shared polling base, SQL Server `UPDLOCK/READPAST`, Postgres `SKIP LOCKED`, 90d cleaner | [`RelationalOutboxProcessorBase.cs`](../../src/Shared/InboxHero.Shared/Outbox/RelationalOutboxProcessorBase.cs), [`SqlOutboxProcessor.cs`](../../src/Shared/InboxHero.Shared/Outbox/SqlOutboxProcessor.cs), [`NpgsqlOutboxProcessor.cs`](../../src/Shared/InboxHero.Shared/Outbox/NpgsqlOutboxProcessor.cs), [`SqlOutboxCleaner.cs`](../../src/Shared/InboxHero.Shared/Outbox/SqlOutboxCleaner.cs) |
| Cosmos Change Feed Functions | Triggers on `Contacts` & `Segments` containers and marks processed docs with 90d TTL | [`OutboxPublisher.cs`](../../src/Services/InboxHero.AzureFunctions/OutboxPublisher.cs), [`PublishContactsEvents.cs`](../../src/Services/InboxHero.AzureFunctions/Functions/PublishContactsEvents.cs), [`PublishSegmentEvents.cs`](../../src/Services/InboxHero.AzureFunctions/Functions/PublishSegmentEvents.cs) |
| Kafka Consumers & Topics | Topic constants, type resolver, single-message handler + idempotency, micro-batch base | [`TopicNames.cs`](../../src/Aspire/InboxHero.Shared.Aspire/TopicNames.cs), [`OutboxEventTypeResolver.cs`](../../src/Shared/InboxHero.Shared/Outbox/OutboxEventTypeResolver.cs), [`KafkaEventsHandler.cs`](../../src/Shared/InboxHero.Shared/Kafka/KafkaEventsHandler.cs), [`IdempotencyStore.cs`](../../src/Shared/InboxHero.Shared/Kafka/IdempotencyStore.cs), [`BatchKafkaConsumerBase.cs`](../../src/Shared/InboxHero.Shared/Kafka/BatchKafkaConsumerBase.cs) |
| Service DbContexts & Storage | Cosmos, SQL Server, PostgreSQL (`pgvector`, materialized views), and Blob helpers | [`ContactManagementDbContext.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/DbContexts/ContactManagementDbContext.cs), [`CsvColumnVectorDbContext.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvColumnVectorDbContext.cs), [`CampaignDbContext.cs`](../../src/Services/InboxHero.CampaignService/Infrastructure/DbContexts/CampaignDbContext.cs), [`AnalyticsDbContext.cs`](../../src/Services/InboxHero.AnalyticsService/Infrastructure/DbContexts/AnalyticsDbContext.cs), [`MaterializedViewRefresher.cs`](../../src/Services/InboxHero.AnalyticsService/Infrastructure/MaterializedViewRefresher.cs), [`AzureBlobTextStorageHelper.cs`](../../src/Shared/InboxHero.Shared/Storage/AzureBlobTextStorageHelper.cs) |
