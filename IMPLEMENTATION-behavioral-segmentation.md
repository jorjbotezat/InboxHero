# Implementation Summary: Behavioral Segmentation

This document details the architectural and technical changes implemented to support behavioral segmentation (filtering by email opens and link clicks) in InboxHero.

## 1. Architectural Overview

The implementation follows an event-driven "Read Model Projection" pattern. Engagement events (opens/clicks) are tracked by the `AnalyticsService`, published to Kafka, and then projected into specialized Elasticsearch indexes by a new dedicated service.

### Key Components:
- **`EngagementProjectionService`**: A new microservice responsible for creating and maintaining Elasticsearch read models optimized for segmentation.
- **Elasticsearch Terms Lookup**: A high-performance "Native Join" strategy that allows the `SegmentationService` to filter contacts based on lists of IDs stored in a separate index.
- **gRPC Streaming**: A boundary-safe way to rebuild search indexes from the primary PostgreSQL store without violating service isolation.

---

## 2. Infrastructure & Contracts

### Shared Contracts
- Moved `AnalyticsEventIngested` and `AnalyticsEventType` to `InboxHero.Shared.Contracts.Analytics`.
- Updated `SharedContractsJsonContext` for optimized source-generated serialization.

### Resource Names
Added the following constants to `ResourceNames.cs`:
- `Services.EngagementProjectionService`
- `ElasticsearchIndex.CampaignEngagements` (Lookup index)
- `ElasticsearchIndex.ContactCampaignInteractions` (Summary index)
- `ElasticsearchIndex.ContactLinkClicks` (Granular index)

---

## 3. Elasticsearch Index Design

We implemented a three-index strategy to balance performance and granularity:

1.  **`campaign-engagements`** (ID: `campaignId`):
    - Stores `openerIds` and `clickerIds` as keyword arrays.
    - Used by the `SegmentationService` for **Terms Lookup** queries.
    - Optimized for "Has opened campaign X" or "Has clicked any link in campaign Y".

2.  **`contact-campaign-interactions`** (ID: `tenantId:contactId:campaignId`):
    - Stores `openCount` and `lastOpenedAt`.
    - Optimized for "Opened campaign X more than 5 times".

3.  **`contact-link-clicks`**:
    - A granular ledger of every individual link click event.
    - Optimized for "Clicked link [URL] in campaign X".

---

## 4. Engagement Projection Service

### Kafka Consumer
Consumes the `analytics-events` topic using a dedicated consumer group: `engagement-projection-analytics-events`.

### Event Handler (`AnalyticsEventIngestedHandler`)
- **EmailOpened**: Increments `openCount` in the summary index and appends the `contactId` to the campaign's `openerIds` array.
- **LinkClicked**: Records the granular click and appends the `contactId` to the campaign's `clickerIds` array.
- **Idempotency**: Uses Painless scripts (`ctx._source.openerIds.contains`) to ensure the same ID isn't added twice to the arrays.

### Rebuild Mechanism (Durable Functions / gRPC)
Allows manual or scheduled reconstruction of all Elasticsearch indexes for a specific tenant without exposing a public HTTP endpoint.
- A background orchestration (`InboxHero.AzureFunctions` Durable Function) initiates the rebuild, scoped to a tenant or globally for all tenants.
- The orchestrator uses a gRPC client to call `AnalyticsService` (via `EngagementGrpcService`) with server-side streaming to export historical engagement events.
- The Durable Functions worker in `InboxHero.AzureFunctions` consumes the stream and writes directly to Elasticsearch using bulk indexing, bypassing the Kafka-based `EngagementProjectionService` path during rebuilds.

---

## 5. Analytics Service (gRPC Provider)

- **`engagement.proto`**: Defined a streaming contract for exporting engagement data.
- **`EngagementGrpcService`**: Implements the server-side streaming. It reads from the `AnalyticsEvents` table in PostgreSQL and streams records back to the caller, maintaining service boundaries.

---

## 6. Segmentation Service Enhancements

### New Criteria Operations
Added support for:
- `HasOpenedCampaign`
- `HasNotOpenedCampaign`
- `HasClickedLink`
- `HasNotClickedLink`

### Optimized Query Strategies
Refactored the query strategies to use native Elasticsearch **Terms Lookup**. 
Instead of fetching thousands of IDs into the service's memory, the query now tells Elasticsearch:
*"Find contacts whose ID is present in the `openerIds` field of document [CampaignId] in the `campaign-engagements` index."*

This achieves a **single interrogation** at the end of the segmentation pipeline, which is both faster and more scalable.

---

## 7. .NET Aspire Integration

The `EngagementProjectionService` is fully integrated into the `AppHost`:
- Referenced as a project resource.
- Linked to `kafka`, `elasticsearch`, and `analytics-service` (gRPC).
- Explicitly waits for infrastructure health before starting.
- Automatically ensures all three Elasticsearch indexes are created with correct mappings on startup.

---

## 9. Maintenance & Rebuilds (Durable Functions)

To ensure reliability for long-running data migrations, maintenance operations have been refactored into **Azure Durable Functions** following a **Fan-out/Fan-in** pattern.

### Unified Approaches:
- **gRPC Everywhere**: Both `SyncContacts` and `RebuildEngagement` now use gRPC streaming to retrieve data from their respective source services (`ContactManagementApi` and `AnalyticsService`). No service touches another's database directly.
- **Discovery & Parallelism**: The orchestrators first "discover" the work (e.g., list of all tenants or campaigns) and then spawn parallel activities to process each unit of work.
- **Scalability**: This architecture supports both single-unit maintenance and full global rebuilds without risk of timeouts or memory exhaustion.

### Maintenance Endpoints:
- `POST /maintenance/sync-contacts?tenantId=...`: Syncs contacts from Cosmos DB to Elasticsearch via gRPC.
- `POST /maintenance/rebuild-engagement`: Rebuilds all behavioral read models from PostgreSQL to Elasticsearch via gRPC.
