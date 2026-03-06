# InboxHero – System Architecture

## 1. Introduction & Goals

InboxHero is a distributed, event-driven **Email Marketing Platform** built on **.NET Aspire** and Azure.  
The system enables users to manage contacts, create segments, design email templates, run campaigns, send emails, and track results.  

### Goals
- Scalable microservices architecture.
- Event-driven with **Kafka** (replacing Service Bus).
- Hybrid storage: **Cosmos DB**, **SQL Server**, and **Elasticsearch**.
- DDD, CQRS, Vertical Slice, and Outbox Pattern for consistency.
- Real-time analytics and dashboards.
- Extensible foundation for **AI-driven email optimization**.

---

## 2. System Context

- **Users** interact with the system through APIs / future Web UI.
- **Microservices** handle core domains:
  - **Contacts**
  - **Segmentation**
  - **Email Templates**
  - **Campaign Management**
  - **Email Sending**
  - **Tracking (Opens & Clicks)**
  - **Analytics & Dashboard**
- **Shared Infrastructure**:
  - Kafka (event bus)
  - Cosmos DB
  - SQL Server
  - Elasticsearch
  - Blob Storage
  - Azure Functions for Outbox & Scheduling

---

## 3. Microservices Overview

| Service              | Description | Storage | Events Published | Events Consumed | External Dependencies |
|----------------------|-------------|---------|------------------|-----------------|-----------------------|
| **Contacts**         | Manages contact CRUD | Cosmos DB + Elasticsearch | ContactCreated, ContactUpdated, ContactDeleted | – | Kafka, Change Feed, Elasticsearch |
| **Segmentation**     | Creates dynamic groups of contacts | Cosmos DB | SegmentCreated, SegmentUpdated | ContactCreated, ContactUpdated, ContactDeleted | Kafka, Elasticsearch |
| **Email Templates**  | Stores templates with versioning | SQL Server + Blob Storage | TemplateCreated, TemplateUpdated, TemplateDeleted | – | Kafka, Blob Storage |
| **Campaign Mgmt**    | Draft, publish, schedule campaigns | SQL Server | CampaignCreated, CampaignPublished, CampaignStarted | SegmentCreated, TemplateCreated | Kafka |
| **Email Sending**    | Sends emails (via Mailhog in dev) | Cosmos DB (history) | EmailSent, EmailFailed | CampaignStarted | Kafka, SMTP/Mailhog |
| **Tracking**         | Tracks opens and link clicks | Cosmos DB + Elasticsearch | EmailOpened, LinkClicked | EmailSent | Kafka, Pixel Redirect, HMAC URLs |
| **Analytics**        | Aggregates events into dashboards | Elasticsearch | – | EmailSent, EmailOpened, LinkClicked, CampaignStarted | Kafka, Elasticsearch |

---

## 4. Cross-Cutting Concerns

- **Outbox Pattern** – Ensures reliability between DB changes and events published to Kafka.
- **ElasticSearch Integration** – Used for contact filtering, segmentation queries, and analytics search.
- **Azure Functions** –  
  - Outbox Processor (polls DB → publishes to Kafka).  
  - Scheduler (triggers campaigns at the right time).  
- **Authentication** – Future: Azure AD B2C or IdentityServer.
- **Resiliency** – Retry policies, Kafka consumer groups, dead letter queues.
- **Observability** – Logging, distributed tracing, metrics.

---

## 5. Roadmap Features

1. Campaign A/B testing  
2. Multi-channel (SMS, Push Notifications)  
3. AI/ML: Send-time optimization  
4. AI-based segmentation  
5. Multi-tenant support  
6. Admin dashboard  
7. GDPR/CCPA compliance features  
8. Campaign approval workflow  
9. Advanced template editor (drag-and-drop)  
10. API keys management  
11. Webhooks for integration  
12. Message retries + poison queue  
13. Data export / import for contacts  
14. Predictive analytics in dashboard  
15. Cost reporting  
16. Subscription preferences center  
17. Role-based access control  
18. Template library marketplace  
19. Plugin system for segmentation rules  
20. Real-time analytics refresh  

---

## 6. Technology Stack

- **Backend**: .NET 8, Aspire
- **Architecture**: DDD, CQRS, Event-Driven, Vertical Slice
- **Messaging**: Kafka (Outbox integration)
- **Databases**: Cosmos DB, SQL Server, Elasticsearch
- **Storage**: Azure Blob Storage
- **Scheduling**: Azure Functions
- **Email Delivery**: SMTP (Mailhog for dev), future SendGrid/Azure Comm
- **Monitoring**: OpenTelemetry, Application Insights
- **CI/CD**: GitHub Actions (future)

---

## 7. Why Microservices?

- **Scalability** – Scale email sending independently of segmentation.  
- **Flexibility** – Each service can evolve independently.  
- **Resilience** – Failures are isolated.  
- **Polyglot persistence** – Best DB for each domain.  
- **Event-driven** – Kafka decouples services.  

### Why not Monolith?
- Would become too complex to scale email sending separately.  
- Harder to adopt multiple storage technologies.  
- Tightly coupled deployments.  

### Why not SOAP?
- Outdated, lacks support for real-time event-driven communication.  
- Kafka-based messaging provides much more flexibility.  

---

## 8. Next Steps

- Finish Kafka refactor for all services.  
- Implement Analytics service with Elasticsearch.  
- Add Authentication & RBAC.  
- Extend Dashboard with real-time stats.  
- Explore ML-based campaign optimization.  

---

## 9. Implementation Status & Gaps

This section summarizes how the current codebase aligns with the architecture above. **Matches** — implementation aligns; **Gaps** — missing or different; **Drift** — technology choices differ from the doc.

### 9.1 Contact Service — Matches

| Aspect | Status | Notes |
|--------|--------|-------|
| Store | ✓ | Cosmos DB (ContactManagementDbContext, Program) |
| Outbox | ✓ | PublishDomainEventInterceptor → OutboxMessage; PublishContactsEvents (Cosmos DB trigger) relays to Kafka |
| Kafka | ✓ | `contact-events`; ContactCreated / ContactUpdated / ContactDeleted |
| Elasticsearch | ✓ | KafkaEventsHandler + contact-events-indexer; ContactSearchDocument indexed to ES |

### 9.2 Segmentation Service — Matches

| Aspect | Status | Notes |
|--------|--------|-------|
| Store | ✓ | Cosmos DB (SegmentationServiceDbContext) |
| Elasticsearch | ✓ | ElasticQueryFactory, CriteriaQueryStrategyResolver, criteria strategies (Equals, Contains, GreaterThan, etc.) |
| Criteria | ✓ | AND/OR and field operations (Criteria, SegmentOperation, CriteriaOperation) |
| gRPC | ✓ | SegmentContactsGrpcService; listSegmentContacts.proto for contact counts and paginated IDs |

### 9.3 Email Template Service — Partial (storage and outbox relay)

| Aspect | Status | Notes |
|--------|--------|-------|
| HTML + JSON | ✓ | AzureBlobTemplateStorage (HTML + BeeFree JSON) |
| Metadata | ✓ | SQL Server (EmailTemplateDbContext) — doc implies SQL + Blob; implemented as such |
| Outbox | ✓ | Outbox table and PublishDomainEventInterceptor present |
| Kafka `template-events` | **Gap** | Consumer (KafkaEventsHandler) on `template-events` exists; **no outbox relay or producer** for `template-events` |

### 9.4 Campaign Service — Partial (Redis, outbox relay, execution)

| Aspect | Status | Notes |
|--------|--------|-------|
| Store | ✓ | SQL Server (CampaignDbContext) |
| Redis | **Gap** | Not in AppHost or Campaign service (execution snapshot cache, rate limiting) |
| Kafka | **Gap** | CampaignCompletedDomainEvent via Outbox; **no outbox relay to Kafka for Campaign**; no `CampaignStarted`; CampaignStartingDomainEventHandler does not transition to Running, freeze snapshot to Redis, or hand off to an email sender |
| Lifecycle | ✓ | Draft, Scheduled, Starting, Running, Paused, Completed, Cancelled, Failed |
| gRPC | ✓ | To Segmentation (ListSegmentContacts); ListCampaignsService; getHtmlEmailTemplate.proto to Email Template |

### 9.5 Campaign Orchestration (Azure Functions) — Partial

| Aspect | Status | Notes |
|--------|--------|-------|
| Timer | ✓ | TriggerScheduledCampaigns, every minute |
| gRPC | ✓ | ListCampaignsServiceClient to Campaign Service |
| Kafka | ✓ | Produces CampaignStartingDomainEvent to `campaigns-events` |
| Idempotency | **Gap** | No idempotency key or duplicate handling in handler or CampaignStartingDomainEventHandler |
| Freeze & execution | **Gap** | Trigger via Kafka only; **freeze to Redis and actual email sending not implemented** |

### 9.6 Email Sending Service — Missing

The architecture’s Akka.NET-based, high-throughput email sending (field replacement, rate limiting, Redis, SMTP/adapters) is **not present** in the repo.

### 9.7 Analytics & Tracking — Missing

Opens, clicks, bounces, Kafka consumers, and Elasticsearch/Cosmos for analytics are **not implemented**.

### 9.8 Infrastructure

| Component | Status | Notes |
|-----------|--------|-------|
| Kafka | ✓ | AppHost: AddKafka; topics `contact-events`, `template-events`, `campaigns-events` |
| Elasticsearch | ✓ | AddElasticsearch, Kibana; Contact and Segmentation use it |
| Redis | **Gap** | Not in AppHost or any service |
| YARP | ✓ | ApiGateway: AddReverseProxy; routes for contacts, segments, templates, campaigns; Scalar/OpenAPI |
| Aspire | ✓ | AppHost: Cosmos, Kafka, Elasticsearch, Kibana, SQL Server, Azure Storage, Azure Functions, gateway, Angular |

### 9.9 Outbox → Kafka Relays

| Service | Outbox | Relay to Kafka |
|---------|--------|----------------|
| Contact | Cosmos (OutboxMessage) | ✓ PublishContactsEvents (Cosmos DB trigger) |
| Campaign | SQL (OutboxMessages) | **Gap** — no relay; `campaigns-events` only from TriggerScheduledCampaigns (CampaignStartingDomainEvent) |
| EmailTemplate | SQL (OutboxMessages) | **Gap** — no producer for `template-events` |
| Segmentation | Cosmos | N/A — consumes `contact-events` only; no outbox relay in doc |

### 9.10 Extra: InboxHero.AzureFunctions

Not in the high-level architecture:

- **PublishContactsEvents** — Cosmos DB trigger → Kafka `contact-events` (Contact outbox relay).
- **SyncTenantContactsToElasticSearchFunction** — Syncs contacts to Elasticsearch (overlaps with ContactManagementApi’s Kafka → Elasticsearch indexing).

### 9.11 Component Overview

```mermaid
flowchart TB
    subgraph impl [Implemented]
        Contact[Contact Service Cosmos+Outbox+Kafka+ES]
        Segment[Segmentation Cosmos+ES+gRPC]
        Template[EmailTemplate SQL+Blob]
        Campaign[Campaign Service SQL+Kafka+gRPC]
        Orch[Campaign Orchestration AF]
        GW[YARP API Gateway]
    end
    subgraph missing [Not in codebase]
        Sender[Email Sending Akka.NET]
        Analytics[Analytics and Tracking]
        Redis[Redis]
    end
    Contact -->|contact-events| Segment
    Orch -->|gRPC ListCampaigns| Campaign
    Orch -->|Kafka CampaignStarting| Campaign
    Campaign -->|gRPC ListSegmentContacts| Segment
    Campaign -.->|would use| Redis
    Campaign -.->|would hand off| Sender
```

### 9.12 Recommended Next Steps

- **Outbox relays:** Add SQL-based outbox relays for Campaign and EmailTemplate so domain events reach Kafka (`campaigns-events`, `template-events`).
- **Redis:** Add Redis to AppHost and to Campaign (and later to a sending service) for execution snapshots and rate limiting.
- **Campaign execution:** In `CampaignStartingDomainEventHandler`: transition to Running, freeze snapshot (e.g. Redis when available), publish `CampaignStarted` / `CampaignCompleted` to Kafka; consider idempotency.
- **Email Sending and Analytics:** Implement when those domains are in scope; the architecture above describes the intended design.
