# InboxHero Architecture Decision Records (ADRs)

Welcome to the **InboxHero Architecture Decision Records (`docs/adr/`)**. Each ADR serves both as an official record of *why* InboxHero is built the way it is—including alternatives rejected and operational trade-offs—and as a practical, code-linked learning guide for engineers onboarding onto the platform.

---

## System Architecture at a Glance

InboxHero is a distributed, multi-tenant email-marketing platform orchestrated with **.NET Aspire** on **.NET 11 (`net11.0`)** and **Angular 22**.

```mermaid
flowchart TB
    Web["InboxHero.Web (Angular 22 Zoneless + Signals, ADR 0008)"]
    Gateway["InboxHero.ApiGateway (YARP + Keycloak JWT + Signed Downloads, ADR 0001 / 0007)"]

    subgraph CoreServices["Core Domain Microservices (Vertical Slices + STJ Source Gen, ADR 0008)"]
        Tenant["TenantManagementService (SQL Server)"]
        Contacts["ContactManagementApi (Cosmos DB + Table Storage + pgvector, ADR 0002 / 0004 / 0006)"]
        Segments["SegmentationService (Cosmos DB + ES; +pgvector in #112-#114, ADR 0003 / 0006)"]
        Templates["EmailTemplateService & TemplateCatalogService (SQL / PG + Blob)"]
        Campaigns["CampaignService (SQL Server + Outbox, ADR 0002)"]
        Sending["EmailSendingService (Akka.NET Actors + Fluid + SMTP, ADR 0004)"]
        Projection["EngagementProjectionService (Kafka -> ES, ADR 0003)"]
        Analytics["AnalyticsService (PostgreSQL + HybridCache + SSE; +pgvector in #112, ADR 0005 / 0006)"]
    end

    subgraph Backbone["Event, Search & Storage Backbone"]
        Kafka[("Kafka + Transactional Outbox (ADR 0002)")]
        ES[("Elasticsearch (contacts-* & campaign-engagements, ADR 0003)")]
        Blob[("Azure Blob Storage (Templates & Async Exports, ADR 0007)")]
        Redis[("Redis (HybridCache & Campaign Staging)")]
    end

    Web --> Gateway
    Gateway --> CoreServices
    Contacts -->|"gRPC & Outbox"| Kafka
    Campaigns --> Kafka
    Sending --> Kafka
    Kafka --> Projection --> ES
    Kafka --> Analytics
    Segments <-->|"Terms Lookup & PIT"| ES
    Contacts <-->|"PIT Export & Sync"| ES
    Segments -.->|"gRPC Grounding (#112-#114, ADR 0006)"| Analytics
    Segments -.->|"gRPC Schema (#112-#114, ADR 0006)"| Contacts
    CoreServices --> Blob
    Analytics <--> Redis
    Sending <--> Redis
```

---

## ADR Index

| ADR | Title | Status | Summary |
| --- | --- | --- | --- |
| [ADR 0001](0001-aspire-gateway-and-multitenant-auth.md) | **.NET Aspire, YARP Gateway & Multi-Tenant Auth** | Accepted | Orchestrates local/cloud topology via `InboxHero.AppHost`, routes edge traffic through `InboxHero.ApiGateway`, and enforces Keycloak JWT + `X-Tenant-Id` multi-tenant RBAC. |
| [ADR 0002](0002-polyglot-persistence-and-transactional-outbox-kafka.md) | **Polyglot Persistence & Transactional Outbox over Kafka** | Accepted | Pairs SQL Server, PostgreSQL, Cosmos DB, and Azure Storage per workload with atomic `OutboxMessage` persistence and reliable Kafka event distribution. |
| [ADR 0003](0003-elasticsearch-segmentation-and-engagement-terms-lookup.md) | **Elasticsearch Segmentation & Engagement Terms Lookup** | Accepted | Executes fast multi-tenant audience queries over `contacts-{tenantId:N}` using server-side `TermsLookup` joins against `campaign-engagements` projected from Kafka. |
| [ADR 0004](0004-akka-net-actor-workflows-email-dispatch-and-csv-import.md) | **Akka.NET Actor Workflows: Email Dispatch & CSV Import** | Accepted | Uses stateful Akka.NET actor hierarchies with DI-per-message scopes for fault-isolated campaign dispatch and staged Azure Table Storage CSV imports. |
| [ADR 0005](0005-realtime-analytics-hmac-tracking-and-sse.md) | **Real-Time Analytics, HMAC Tracking Security & SSE** | Accepted | Protects public `/t/o` & `/t/c` tracking with `HMAC-SHA256` + IP hashing, ingests via HybridCache -> Kafka -> PostgreSQL micro-batches & `COPY`, and fans out 1s live updates via SSE. |
| [ADR 0006](0006-ai-capabilities-pgvector-rag-and-natural-language-segmentation.md) | **AI Capabilities, `pgvector` RAG & Natural-Language Segmentation** | Accepted | Unifies Gemini multi-model fallback, offline deterministic vectors, learned CSV mapping, async executive summaries, and `#78` gRPC-grounded natural-language segmentation. |
| [ADR 0007](0007-async-streaming-data-exports-csv-and-excel.md) | **Asynchronous Streaming Data Exports (CSV & Excel)** | Accepted | Offloads 100k+ row CSV/OpenXML exports to bounded `Channel<T>` workers streaming to Azure Blob Storage with SSE progress, 15-min HMAC downloads, and hourly TTL cleanup. |
| [ADR 0008](0008-modern-frontend-vertical-slices-and-source-gen-serialization.md) | **Minimal API Vertical Slices, Source-Gen Serialization & Zoneless Angular 22** | Accepted | Standardizes Minimal API `IEndpoint` + MediatR two-file vertical slices (no MVC controllers, no N-tier layers), STJ `JsonSerializerContext` + Protobuf gRPC, zoneless signals-based Angular 22, Vitest, and a zero-warnings SonarCloud gate. |
| [ADR 0009](0009-relational-database-strategy-and-template-catalog-isolation.md) | **Dual Relational Strategy, Template Catalog Isolation & Hardened Thumbnails** | Accepted | Formalizes SQL Server (`UPDLOCK/READPAST` + Temporal Tables `#149`/`#150`) alongside PostgreSQL 17, isolates `TemplateCatalogService` storage (`inboxHero-template-catalog-storage`) with copy-on-clone semantics, and replaces Kafka thumbnail self-consumption with an SSRF-guarded bounded `Channel` worker. |
| [ADR 0010](0010-marketing-automation-and-journey-flow-engine.md) | **Marketing Automation & User Journey Flow Engine** | Accepted | Introduces `InboxHero.JourneyService` backed by SQL Server (`JourneyDb`, temporal `Journeys`, `UPDLOCK/READPAST` wake worker), evergreen `CampaignKind.JourneyStep` dispatch, race-free `ContactCriteriaEvaluator`, and live SSE node metrics. |

---

## Suggested Reading Order for Onboarding Engineers

If you are joining InboxHero for the first time, read the ADRs in this sequence to build a mental model from the platform edge inward:

1. **Foundation & Boundaries**: Start with [ADR 0001](0001-aspire-gateway-and-multitenant-auth.md) (how services boot, route through YARP, and isolate tenants) and [ADR 0008](0008-modern-frontend-vertical-slices-and-source-gen-serialization.md) (how every endpoint, serializer, Angular view, and PR quality check is structured).
2. **Data & Event Flow**: Read [ADR 0002](0002-polyglot-persistence-and-transactional-outbox-kafka.md) to see why each microservice picks its database and how `OutboxMessage` + Kafka connect services reliably, and [ADR 0009](0009-relational-database-strategy-and-template-catalog-isolation.md) for the dual SQL Server / PostgreSQL 17 strategy, `TemplateCatalogService` storage isolation, and hardened Playwright thumbnails.
3. **Core Audience & Messaging Engines**: Dive into [ADR 0003](0003-elasticsearch-segmentation-and-engagement-terms-lookup.md) (Elasticsearch querying & engagement projection) and [ADR 0004](0004-akka-net-actor-workflows-email-dispatch-and-csv-import.md) (Akka.NET actors for sending emails and importing CSVs).
4. **High-Throughput Analytics, Exports & AI**: Finish with [ADR 0005](0005-realtime-analytics-hmac-tracking-and-sse.md) (tracking security, micro-batches, and SSE), [ADR 0007](0007-async-streaming-data-exports-csv-and-excel.md) (streaming large CSV/Excel exports), and [ADR 0006](0006-ai-capabilities-pgvector-rag-and-natural-language-segmentation.md) (`pgvector` RAG, executive summaries, and `#78` natural-language segmentation).
