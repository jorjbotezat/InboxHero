# InboxHero — Architecture

This document is the canonical **short-form** architecture reference for contributors and agents. For feature lists, ports, Kafka topic tables, and onboarding, see the root [README.md](../README.md). For full agent review criteria, see [.github/agents/architecture-agent.md](../.github/agents/architecture-agent.md).

---

## Platform summary

InboxHero is an event-driven microservices platform (.NET 10, .NET Aspire, Kafka, multiple data stores). Core patterns: DDD, CQRS, vertical slices, outbox-to-Kafka publishing, Elasticsearch for contact search and segment evaluation, PostgreSQL for analytics storage.

---

## Behavioral segmentation & engagement projections

**Decision:** Elasticsearch **behavioral read models** for segmentation (e.g. opens/clicks per contact–campaign) are owned by a dedicated **`InboxHero.EngagementProjectionService`**.

| Aspect | Responsibility |
|--------|----------------|
| **AnalyticsService** | HTTP open/click tracking, HMAC validation, PostgreSQL persistence, outbox publication of `AnalyticsEventIngested` to `analytics-events`, materialized views for dashboards. |
| **EngagementProjectionService** | Kafka consumer on `analytics-events` with its **own consumer group** (e.g. `engagement-projection-analytics-events`); deserializes **`AnalyticsEventIngested`** and handles **`EmailOpened`** / **`LinkClicked`** only; upserts documents into behavioral Elasticsearch indexes used by segmentation. |

**Rationale:** Keeps the tracking API and relational analytics on one deployable while isolating Elasticsearch projection work (indexing load, retries, mapping changes) from the hot request path. **Alternative considered:** extra vertical slices inside `AnalyticsService` (hosted consumer or MediatR handlers) would reduce the number of services but couples indexing to the same process as pixel/redirect traffic and operational scaling for that service.

**Event source:** Open and click engagement **do not** come from `email-events`; they flow **TrackOpen/TrackClick → outbox → `analytics-events`** as `AnalyticsEventIngested`, consistent with the Email Tracking pipeline in the architecture agent.

---

## Service inventory

| Service | Storage | Publishes | Consumes | Status |
|---------|---------|-----------|----------|--------|
| ContactManagementApi | Cosmos DB + Elasticsearch | `contact-events` | — | Complete |
| SegmentationService | Cosmos DB + Elasticsearch | `segment-events` | `contact-events` | Complete |
| EmailTemplateService | SQL Server + Blob Storage | `template-events` | — | Complete |
| CampaignService | SQL Server + Redis | `campaigns-events` | `segment-events` | Complete |
| AnalyticsService | PostgreSQL + Redis | `analytics-events` | `campaigns-events`, `analytics-events` | In progress |
| EngagementProjectionService | Elasticsearch | — | `analytics-events` (behavioral projection only) | In progress |
| EmailSendingService | — | `email-events` | `campaigns-events` | Not implemented |
| ApiGateway | — (YARP) | — | — | Complete |
| AzureFunctions (Contacts) | — | — | Cosmos DB Change Feed | Complete |
| AzureFunctions (Campaigns) | — | `campaigns-events` | gRPC → CampaignService | Complete |

_Status values match house style in the Architecture Agent; adjust rows there when implementation status changes._
