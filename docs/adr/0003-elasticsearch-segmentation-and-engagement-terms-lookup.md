# ADR 0003: Elasticsearch Per-Tenant Indexing, Engagement Projection, and Server-Side Terms Lookup Segmentation

- **Status:** Accepted
- **Date:** 2026-12-03
- **Services Affected:** `InboxHero.Shared.Aspire`, `InboxHero.Shared.Contracts`, `InboxHero.ContactManagementApi`, `InboxHero.EngagementProjectionService`, `InboxHero.SegmentationService`, `InboxHero.CampaignService`

---

## 1. Context & Problem Statement

InboxHero's segmentation engine must evaluate arbitrary, nested boolean rules combining:

1. **Demographic & Custom-Field Filters** across 100k+ contacts per tenant (e.g., `email Contains "@acme.com" AND customFields.number.lifetime_value > 500 AND customFields.boolean.vip = true`), where every tenant defines its own custom fields at runtime.
2. **Behavioral Engagement Filters** across campaigns and individual links (e.g., *"contacts who opened Campaign A, did NOT click Link X in Campaign A, and live in France"*).
3. **High-Volume Streaming** for campaign recipient hydration (`CampaignService`) and asynchronous CSV exports without hitting Elasticsearch's default 10,000-document `from + size` deep-pagination ceiling.

Executing behavioral joins in application memory (fetching 100k contact IDs from PostgreSQL/AnalyticsService and passing an enormous `terms` array over HTTP into Elasticsearch) causes severe network serialization overhead, exceeds Elasticsearch clause limits, and breaks down under concurrent campaign dispatches.

---

## 2. Decision & Architecture

We decouple write models (Cosmos DB / Kafka events) from read/query models in **Elasticsearch** using three specialized patterns:

1. **Per-Tenant Contact Indices (`contacts-{tenantId:N}`)** backed by a shared index template (`contacts-template`) with typed `DynamicTemplates` for `customFields.*`.
2. **Idempotent Kafka-to-Elasticsearch Projection (`EngagementProjectionService`)** that maintains `campaign-engagements` documents (`sentIds`, `failedIds`, `openerIds`, `clickerIds`) via Painless script upserts.
3. **Server-Side Elasticsearch Terms Lookup (`CampaignEngagementTermsLookup`) + Point-in-Time (`PIT`) Streaming (`SegmentSearchService`)** so behavioral criteria are joined *inside* the Elasticsearch cluster and large segments stream safely with constant memory.

### End-to-End Indexing, Projection & Query Flow

```mermaid
flowchart TB
    subgraph ContactSync["Contact Indexing Pipeline"]
        CosmosContacts["Cosmos DB (Contacts)"] -->|"Change Feed -> contact-events"| ContactHandler["ContactCreated / Updated / Deleted Handlers"]
        ContactHandler -->|"ContactSearchIndexer"| TenantIdx["ES: contacts-{tenantId:N} (pattern: contacts-*)"]
    end

    subgraph EngagementSync["Engagement Projection Pipeline"]
        EmailTopic["Kafka: email-events (EmailSentEvent, EmailFailedEvent)"] --> Consumer["BatchEngagementProjectionConsumer (500 msgs / 100ms)"]
        AnalyticsTopic["Kafka: analytics-events (EmailOpened, LinkClicked)"] --> Consumer
        Consumer -->|"Painless Script Upsert (RetryOnConflict=5)"| CampEngIdx["ES: campaign-engagements (doc: {campaignId:N} & {campaignId:N}:{linkId:N})"]
        Consumer -->|"Painless Increment"| InteractIdx["ES: contact-campaign-interactions"]
        Consumer -->|"Bulk IndexMany"| ClickIdx["ES: contact-link-clicks"]
    end

    subgraph SegmentEval["Segmentation Query & Streaming"]
        Criteria["Criteria Tree (AND / OR + Leaves)"] --> Factory["ElasticQueryFactory + CriteriaQueryStrategyResolver"]
        Factory -->|"Standard & customFields.* queries"| TenantIdx
        Factory -->|"Terms Lookup (index: campaign-engagements, path: openerIds/sentIds/clickerIds/failedIds)"| CampEngIdx
        TenantIdx -->|"OpenPointInTime (2m) + search_after (_shard_doc)"| GrpcStream["SegmentContactsGrpcService (gRPC Stream)"]
    end
```

### Step-by-Step Code Walkthrough

#### 1. Per-Tenant Contact Indices & Dynamic Custom Fields

- **Index Naming:** [`ResourceNames.cs`](../../src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs) defines `ElasticsearchIndex.GetTenantContactsIndex(Guid tenantId)`, producing `contacts-{tenantId:N}` (e.g., `contacts-0192...`).
- **Index Template & Typed Custom Fields:** On startup, `ContactManagementApi` invokes `EnsureElasticsearchIndexesAsync()`, applying [`ContactEventIndex.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Elasticsearch/ContactEventIndex.cs) (`IEventIndexTemplate`) for pattern `contacts-*` (`NumberOfShards = 1`, `NumberOfReplicas = 0`).
  - Standard fields (`email`, `firstName`, `lastName`, `phoneNumber`, `company`, `jobTitle`) are mapped as `text` with a `.keyword` subfield (`CreateKeywordTextProperty`), while `id` and `tenantId` are `keyword` and `createdAt` / `lastModifiedAt` are `date`.
  - Four `DynamicTemplates` match [`ContactCustomFieldsDocument.cs`](../../src/Shared/InboxHero.Shared.Contracts/Contacts/ContactCustomFieldsDocument.cs) buckets automatically without per-tenant mapping migrations:
    - `customFields.string.*` → `text` + `.keyword`
    - `customFields.number.*` → `double`
    - `customFields.date.*` → `date`
    - `customFields.boolean.*` → `boolean`
  - [`ContactFieldPathResolver.cs`](../../src/Shared/InboxHero.Shared.Contracts/Contacts/ContactFieldPathResolver.cs) validates custom field keys (`^[a-z][a-z0-9_]{0,63}$`), rejects reserved names, and resolves field types for both UI and query strategies.
- **Document Indexing:** [`ContactCreatedDomainEventHandler.cs`](../../src/Services/InboxHero.ContactManagementApi/EventHandlers/ContactCreatedDomainEventHandler.cs) and [`ContactSearchIndexer.cs`](../../src/Services/InboxHero.ContactManagementApi/EventHandlers/ContactSearchIndexer.cs) index [`ContactSearchDocument.cs`](../../src/Shared/InboxHero.Shared.Contracts/Contacts/ContactSearchDocument.cs) into `contacts-{tenantId:N}` using deterministic document IDs (`ComposeEsId` = `{tenantId:N}:{id:N}`).

#### 2. Idempotent Engagement Projection (`EngagementProjectionService`)

[`BatchEngagementProjectionConsumer.cs`](../../src/Services/InboxHero.EngagementProjectionService/Infrastructure/BatchEngagementProjectionConsumer.cs) extends `BatchKafkaConsumerBase` and runs two hosted instances subscribed to `analytics-events` and `email-events`. For each micro-batch (up to 500 events or 100ms), it projects three indices:

1. **`campaign-engagements` ([`CampaignEngagementIndex.cs`](../../src/Services/InboxHero.EngagementProjectionService/Infrastructure/Elasticsearch/CampaignEngagementIndex.cs), [`CampaignEngagementDocument.cs`](../../src/Services/InboxHero.EngagementProjectionService/Domain/CampaignEngagementDocument.cs)):**
   - **Campaign-level document (`docId = {campaignId:N}`):** Maintains four `keyword` ID arrays: `sentIds`, `failedIds`, `openerIds`, and `clickerIds`.
   - **Per-link document (`docId = {campaignId:N}:{linkId:N}`):** Maintains `clickerIds` for each tracked link in a campaign.
   - **Idempotent Painless Script Upsert:** `UpdateEngagementDocumentAsync` uses `RetryOnConflict(5)` and an inline Painless script that builds a `HashSet` over the existing array and only appends new contact IDs (`if (existing.add(id)) { ctx._source[field].add(id); }`). Replayed Kafka batches or duplicate opens/clicks never create duplicate IDs in `campaign-engagements`.
2. **`contact-campaign-interactions`:** Upserts `{tenantId:N}:{contactId:N}:{campaignId:N}` incrementing `openCount` and updating `lastOpenedAt` (`RetryOnConflict(3)`).
3. **`contact-link-clicks`:** Bulk-indexes (`BulkAsync`) granular click audit documents (`tenantId`, `contactId`, `campaignId`, `linkId`, `url`, `timestamp`).

#### 3. Criteria Tree Compilation & Server-Side Terms Lookup (`SegmentationService`)

- **Recursive Criteria Evaluation:** [`Criteria.cs`](../../src/Services/InboxHero.SegmentationService/Domain/Criteria.cs) models an arbitrary tree of `SegmentOperation` (`And` / `Or`) internal nodes and `CriteriaOperation` leaf nodes. [`ElasticQueryFactory.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/ElasticQueryFactory.cs) compiles the tree into an Elasticsearch `BoolQuery` (`Must` for `And`, `Should` with `MinimumShouldMatch = 1` for `Or`) wrapped in an outer `Must` alongside a mandatory `tenantId` `TermQuery`.
- **Strategy Resolution:** [`CriteriaQueryStrategyResolver.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/CriteriaQueryStrategyResolver.cs) dispatches each [`CriteriaOperation.cs`](../../src/Services/InboxHero.SegmentationService/Domain/CriteriaOperation.cs) to an `ICriteriaQueryStrategy`:
  - **Attribute operations:** `Equals`, `NotEquals`, `Contains`, `GreaterThan`, `LessThan`.
  - **Behavioral operations (Terms Lookup):** [`CampaignEngagementTermsLookup.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/CampaignEngagementTermsLookup.cs) generates a `TermsQuery` on contact field `"id"` with `TermsLookup` pointing directly to `Index = "campaign-engagements"`, `Id = docId`, `Path = path`. Elasticsearch fetches the array of matching contact IDs **internally across nodes** without returning them to `SegmentationService`:
    - `HasOpenedCampaign` ([`HasOpenedCampaignQueryStrategy.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/HasOpenedCampaignQueryStrategy.cs)) → `TermsLookup(docId: "{campaignId:N}", path: "openerIds")`.
    - `HasNotOpenedCampaign` ([`HasNotOpenedCampaignQueryStrategy.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/HasNotOpenedCampaignQueryStrategy.cs)) → `BoolQuery { Must = [TermsLookup(..., "sentIds")], MustNot = [TermsLookup(..., "openerIds")] }`. Scoping `Must` to `sentIds` ensures *"has not opened"* only matches contacts who actually *received* the campaign, rather than every un-targeted contact in the tenant.
    - `HasClickedLink` / `HasNotClickedLink` → analogous `sentIds` / `clickerIds` lookups on `{campaignId:N}`.
    - `HasClickedSpecificLink` / `HasNotClickedSpecificLink` ([`HasClickedSpecificLinkQueryStrategy.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/HasClickedSpecificLinkQueryStrategy.cs), [`HasNotClickedSpecificLinkQueryStrategy.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/HasNotClickedSpecificLinkQueryStrategy.cs)) → parsed via [`CampaignEngagementValueParser.cs`](../../src/Services/InboxHero.SegmentationService/Domain/CampaignEngagementValueParser.cs) into `{campaignId:N}:{linkId:N}` (`clickerIds`) and `{campaignId:N}` (`sentIds`).
    - `HasFailedCampaignDelivery` ([`HasFailedCampaignDeliveryQueryStrategy.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/HasFailedCampaignDeliveryQueryStrategy.cs)) → `TermsLookup(docId: "{campaignId:N}", path: "failedIds")`.

#### 4. Point-in-Time (`PIT`) Streaming for 100k+ Contacts

For campaign dispatch and CSV exports, [`SegmentSearchService.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Services/SegmentSearchService.cs) implements `StreamContactsAsync`:

1. Opens an Elasticsearch **Point-in-Time** snapshot on `contacts-{tenantId:N}` with `KeepAlive = "2m"` (returning an empty stream cleanly if the tenant index returns `404`).
2. Pages through batches (`batchSize` clamped to `1..2000`) sorted deterministically by `_shard_doc` ascending using `SearchAfter(lastHit.Sort)`—avoiding `from + size` limits and snapshot drift if contacts are mutated mid-stream.
3. Closes the PIT in a `finally` block (`ClosePointInTimeBestEffortAsync`).
4. [`SegmentContactsGrpcService.cs`](../../src/Services/InboxHero.SegmentationService/Grpc/Services/SegmentContactsGrpcService.cs) streams each `ContactSearchDocument` directly over gRPC (`StreamSegmentContacts`) to `CampaignService` during campaign launch.

---

## 3. Trade-Offs & Alternatives Considered

| Choice | Alternative Considered | Rationale & Trade-Offs |
| :--- | :--- | :--- |
| **Per-Tenant Indices (`contacts-{tenantId:N}`)** | Single shared `contacts` index filtered by `tenantId` | **Why chosen:** Physical index isolation per tenant avoids noisy-neighbor shard skew, prevents field-mapping explosions across tenants with different custom fields, and makes tenant offboarding an instant index delete. **Caveat:** If a deployment grows to tens of thousands of tiny tenants, shard-per-tenant overhead would require switching to routed shared indices or index-per-tier. |
| **Elasticsearch Terms Lookup on `campaign-engagements`** | Querying PostgreSQL/AnalyticsService over gRPC for opener/clicker IDs and passing them into ES `terms` | **Why chosen:** Keeps the join inside Elasticsearch, handles 100k+ engagement lists in milliseconds with minimal microservice memory/network traffic, and combines seamlessly with arbitrary nested `AND`/`OR` demographic criteria. **Caveat:** `campaign-engagements` arrays grow with campaign audience size (for multi-million-recipient campaigns, ES `index.max_terms_count` and document size limits must be monitored), and projection is eventually consistent via Kafka. |
| **Point-in-Time (`PIT`) + `search_after` (`_shard_doc`)** | Scroll API or `from`/`size` pagination | **Why chosen:** Scroll API is deprecated in favor of PIT in modern Elasticsearch; sorting by `_shard_doc` gives Elasticsearch its fastest shard-local cursor scan with consistent point-in-time reads. **Caveat:** Holding a PIT consumes minor segment reader resources for up to `KeepAlive = 2m` if a consumer disconnects before `finally` closes it. |

---

## 4. Key Code References

| Component | Purpose | File |
| :--- | :--- | :--- |
| Index Names & Templates | Tenant index naming, `contacts-template`, `campaign-engagements`, `DynamicTemplates` | [`ResourceNames.cs`](../../src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs), [`ContactEventIndex.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Elasticsearch/ContactEventIndex.cs) |
| Contact Search Contracts | Document schema, `ComposeEsId`, custom field buckets, path & key validation | [`ContactSearchDocument.cs`](../../src/Shared/InboxHero.Shared.Contracts/Contacts/ContactSearchDocument.cs), [`ContactCustomFieldsDocument.cs`](../../src/Shared/InboxHero.Shared.Contracts/Contacts/ContactCustomFieldsDocument.cs), [`ContactFieldPathResolver.cs`](../../src/Shared/InboxHero.Shared.Contracts/Contacts/ContactFieldPathResolver.cs) |
| Contact Indexer | Indexes contact domain events into `contacts-{tenantId:N}` | [`ContactSearchIndexer.cs`](../../src/Services/InboxHero.ContactManagementApi/EventHandlers/ContactSearchIndexer.cs), [`ContactCreatedDomainEventHandler.cs`](../../src/Services/InboxHero.ContactManagementApi/EventHandlers/ContactCreatedDomainEventHandler.cs) |
| Engagement Projection | Micro-batched Kafka consumer + Painless script upserts into `campaign-engagements` | [`BatchEngagementProjectionConsumer.cs`](../../src/Services/InboxHero.EngagementProjectionService/Infrastructure/BatchEngagementProjectionConsumer.cs), [`CampaignEngagementIndex.cs`](../../src/Services/InboxHero.EngagementProjectionService/Infrastructure/Elasticsearch/CampaignEngagementIndex.cs), [`CampaignEngagementDocument.cs`](../../src/Services/InboxHero.EngagementProjectionService/Domain/CampaignEngagementDocument.cs), [`AnalyticsEventIngestedHandler.cs`](../../src/Services/InboxHero.EngagementProjectionService/EventHandlers/AnalyticsEventIngestedHandler.cs) |
| Segment Criteria & Factory | Recursive `Criteria` tree, `CriteriaOperation`, `ElasticQueryFactory`, strategy resolver | [`Criteria.cs`](../../src/Services/InboxHero.SegmentationService/Domain/Criteria.cs), [`CriteriaOperation.cs`](../../src/Services/InboxHero.SegmentationService/Domain/CriteriaOperation.cs), [`ElasticQueryFactory.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/ElasticQueryFactory.cs), [`CriteriaQueryStrategyResolver.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/CriteriaQueryStrategyResolver.cs) |
| Terms Lookup Strategies | Server-side `TermsLookup` builders for opens, non-opens, clicks, link clicks, failures | [`CampaignEngagementTermsLookup.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/CampaignEngagementTermsLookup.cs), [`HasOpenedCampaignQueryStrategy.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/HasOpenedCampaignQueryStrategy.cs), [`HasNotOpenedCampaignQueryStrategy.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/HasNotOpenedCampaignQueryStrategy.cs), [`HasClickedSpecificLinkQueryStrategy.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/HasClickedSpecificLinkQueryStrategy.cs), [`CampaignEngagementValueParser.cs`](../../src/Services/InboxHero.SegmentationService/Domain/CampaignEngagementValueParser.cs) |
| PIT Search & gRPC Stream | Point-in-Time + `search_after` cursor streaming to `CampaignService` | [`SegmentSearchService.cs`](../../src/Services/InboxHero.SegmentationService/Infrastructure/Services/SegmentSearchService.cs), [`SegmentContactsGrpcService.cs`](../../src/Services/InboxHero.SegmentationService/Grpc/Services/SegmentContactsGrpcService.cs) |
