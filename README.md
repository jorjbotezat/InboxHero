<p align="center">
  <img src="docs/assets/readme-banner.svg" alt="InboxHero — Cloud-Native Distributed Email Marketing Platform" width="100%" />
</p>

<p align="center">
  <img src="https://img.shields.io/badge/.NET-11-11A89A?style=flat-square&labelColor=1D2A3A" alt=".NET 11" />
  <img src="https://img.shields.io/badge/.NET%20Aspire-17-11A89A?style=flat-square&labelColor=1D2A3A" alt=".NET Aspire 17" />
  <img src="https://img.shields.io/badge/Angular-22-11A89A?style=flat-square&labelColor=1D2A3A" alt="Angular 22" />
  <img src="https://img.shields.io/badge/Apache%20Kafka-Event%20Driven-11A89A?style=flat-square&labelColor=1D2A3A" alt="Apache Kafka" />
  <img src="https://img.shields.io/badge/Akka.NET-Actor%20Pool-11A89A?style=flat-square&labelColor=1D2A3A" alt="Akka.NET" />
  <a href="https://jorjbotezat.github.io/InboxHero/"><img src="https://img.shields.io/badge/EventCatalog-Live%20Docs-11A89A?style=flat-square&labelColor=1D2A3A" alt="EventCatalog Live Docs" /></a>
</p>

# InboxHero

**InboxHero** is a cloud-native, distributed **Email Marketing Platform** built with **.NET 11**, **.NET Aspire 17**, and **Angular 22**. It lets teams manage contacts, build dynamic and engagement-driven segments, design email templates with a visual editor, run campaigns at scale, and track results in real time — all backed by an event-driven microservices architecture.

---

## Table of Contents

- [Features](#features)
- [Architecture](#architecture)
- [Architecture Decision Records (ADRs)](docs/adr/README.md)
- [Interactive EventCatalog](https://jorjbotezat.github.io/InboxHero/)
- [Services](#services)
- [Technology Stack](#technology-stack)
- [Project Structure](#project-structure)
- [Getting Started](#getting-started)
- [Running the App](#running-the-app)
- [Running Tests](#running-tests)
- [CI & Code Quality](#ci--code-quality)
- [First-Time Setup (Users & Tenants)](#first-time-setup-users--tenants)
- [Kafka Topics](#kafka-topics)
- [API Gateway & Documentation](#api-gateway--documentation)
- [Roadmap](#roadmap)

---

## Features

- **Contact Management & AI-Assisted CSV Import** — Create, update, delete, and search contacts with dynamic per-tenant **Custom Fields** and Elasticsearch-backed search. Bulk CSV import analyzes headers and sample rows to suggest column mappings using PostgreSQL `pgvector` learned mappings and Google Gemini, stages rows in Azure Table Storage with confirmed mappings, processes jobs with Akka.NET actors, supports conflict resolution, and streams progress over Server-Sent Events (SSE).
- **Dynamic & Engagement-Driven Segmentation** — Build contact groups from AND/OR criteria trees (field comparisons plus campaign engagement such as opened, clicked any/specific link, or failed delivery) evaluated against Elasticsearch. Segments can be created directly from the Campaign Analytics page or the Segment Builder.
- **Email Template Editor & Catalog** — Design responsive emails with the Unlayer visual editor (`angular-email-editor`), start from a curated global **Template Catalog**, and generate template thumbnails stored in Azure Blob Storage.
- **Campaign Lifecycle** — Draft → Scheduled → Starting → Running → Completed, with Pause, Resume, Cancel, and Failed handling.
- **High-Throughput Email Sending (100k+ Scale)** — Akka.NET round-robin pool of `EmailSenderActor` workers (50 for SMTP, 250 in simulation mode by default) with single-flight backpressure, gRPC recipient streaming, bulk Redis multi-key operations, and delivery simulation/throttling controlled at runtime via Azure App Configuration.
- **Demo Data Seeding** — Aspire dashboard commands seed demo tenants, custom fields, Bogus-generated contacts (up to 250,000), segments, and starter catalog templates.
- **Open & Click Tracking** — Pixel-based open tracking and HMAC-signed redirect URLs for link-click tracking.
- **Real-Time Analytics & AI Executive Summaries** — Live campaign metrics streamed via SSE, aggregated summaries backed by PostgreSQL materialized views (refresh coordinated with PostgreSQL advisory locks), and automated **AI Campaign Executive Summaries** (`Microsoft.Extensions.AI` `IChatClient` with Google Gemini) surfacing verdicts, engagement highlights, link takeaways, and prioritized recommendations in the Angular campaign analytics dashboard.
- **Authentication & RBAC** — Keycloak OIDC with JWT validation, five tenant-scoped roles (`TenantOwner`, `CampaignManager`, `TemplateDesigner`, `ContactManager`, `Analyst`), a global `PlatformAdmin` realm role, and a tenant switcher UI.
- **Multi-Tenancy** — Tenant memberships are Keycloak groups (`/tenants/{tenantId}/{role}`) emitted in the JWT `groups` claim. The active tenant is sent in the `X-Tenant-Id` header; `TenantMiddleware` sets the tenant context and `TenantRoleHandler` enforces membership and roles.
- **Invitation Workflow** — A `TenantOwner` invites users by email; `TenantManagementService` provisions them in Keycloak with a 72-hour single-use token.
- **Reliable Event Publishing** — The Outbox Pattern guarantees at-least-once delivery of domain events to Kafka.
- **API Gateway** — Single YARP-based entry point with JWT validation and aggregated OpenAPI docs in the Scalar UI.

---

## Architecture

InboxHero is an **event-driven microservices** application following **Domain-Driven Design (DDD)**, **CQRS**, **Vertical Slice Architecture**, and the **Outbox Pattern**. Everything (services, infrastructure containers, emulators, and dev tooling) is orchestrated by the .NET Aspire AppHost in [`src/Aspire/InboxHero.AppHost/Program.cs`](src/Aspire/InboxHero.AppHost/Program.cs).

- **[Architecture Decision Records (`docs/adr/`)](docs/adr/README.md)** — Engineering walkthroughs, Mermaid sequence diagrams, and trade-offs across every subsystem.
- **[Interactive Architecture & EventCatalog](https://jorjbotezat.github.io/InboxHero/)** ([`docs/eventcatalog/`](docs/eventcatalog/)) — Searchable visual graph of every Domain, Microservice, Kafka Channel (`TopicNames`), Event schema, `.proto` gRPC contract, and end-to-end Flow. Run locally via `npm --prefix docs/eventcatalog run dev` or click **Start** on the `eventcatalog` resource in the Aspire Dashboard.

```
┌─────────────────────────────────────────────────────────────────────┐
│                 Angular 22 Web UI (Port 4200)                       │
└────────────────────────────────┬────────────────────────────────────┘
                                 │ OIDC (login redirect)
                     ┌───────────┴──────────┐
                     │    Keycloak IdP      │
                     │    (Port 18080)      │
                     └───────────┬──────────┘
                                 │ Bearer JWT + X-Tenant-Id
┌────────────────────────────────▼────────────────────────────────────┐
│              YARP API Gateway (Ports 5000 / 5001)                   │
│          JWT validation · /api/* routes · Scalar /scalar/v1         │
└──┬────────┬────────┬────────┬────────┬────────┬────────┬────────────┘
   ▼        ▼        ▼        ▼        ▼        ▼        ▼
Contact  Segment  Template Template Campaign Analytics Tenant
  API    Service  Service  Catalog  Service  Service   Mgmt
Cosmos   Cosmos   SQL Srv  Postgres SQL Srv  Postgres  SQL Srv
+ES      +ES      +Blob    +Blob    +Redis   +Redis    +Keycloak
+Tables  +Redis                                         Admin API
+pgvector
+Redis
   │        │        │                 │        │
   └────────┴────────┴───── Apache Kafka (domain events) ──────┐
                                       │                        │
        ┌──────────────────────────────┼──────────────────────┐ │
        ▼                              ▼                      ▼ ▼
 Email Sending Service      Engagement Projection     Azure Functions
 (Akka.NET + Redis +        Service (Kafka → ES       (Cosmos outbox relays,
  App Config + Mailpit)     engagement indices)        maintenance, scheduler)
```

### Core Patterns

| Pattern | Where Used |
|---|---|
| **Outbox Pattern** | Contact & Segmentation (Cosmos DB outbox documents relayed by Azure Functions change-feed triggers); Email Template & Campaign (SQL Server outbox relayed by `SqlOutboxProcessor`) |
| **CQRS + MediatR** | Every feature is a command or query handler behind an `IRequest<T>` |
| **Vertical Slice Architecture** | Each feature lives in `Features/<Area>/<ActionName>/` with an `*Endpoint.cs` (endpoint + `*Request`/`*Response` records) and a `*Command.cs`/`*Query.cs` (MediatR request + handler) |
| **Domain-Driven Design** | Aggregate roots (`Contact`, `Segment`, `EmailTemplate`, `Campaign`) own their invariants |
| **gRPC** | Synchronous inter-service calls (Campaign → Segmentation, Campaign → Email Template, Campaign Azure Functions → Campaign `ListCampaignsService`, Email Sending → Analytics `TrackingSimulation` in simulation mode, Azure Functions → Contact/Analytics exports, AppHost seed commands) |
| **Actor Model (Akka.NET)** | Email Sending Service (tenant/campaign coordinators + sender pool) and Contact Management CSV import jobs |
| **JSON Source Generation** | `JsonSerializerContext` per service for HTTP contracts and Kafka events |

---

## Services

### API Gateway
**Port 5000 (HTTP) / 5001 (HTTPS)** · YARP + Scalar

Single entry point for the Angular frontend. Validates JWT Bearer tokens (issued by Keycloak) before forwarding requests, routes all `/api/*` requests to the appropriate backend service, and in `Development` aggregates each service's OpenAPI document (`/openapi/v1.json`) into a unified [Scalar](https://scalar.com) UI at `/scalar/v1` and exposes the gateway's HTTPS endpoint through an anonymous Dev Tunnel (`inboxhero-gateway`).

### Contact Management API
**Port 5100 (HTTP) / 5101 (HTTPS)** · Cosmos DB + Elasticsearch + Azure Table Storage + PostgreSQL (`pgvector`) + Akka.NET + Redis

Manages the contact database with per-tenant custom field schemas. Publishes `ContactCreatedDomainEvent`, `ContactUpdatedDomainEvent`, and `ContactDeletedDomainEvent` via the outbox; a Kafka consumer on `contact-events` indexes contacts into Elasticsearch (`contacts-*` indices) for full-text and field-based search. Hosts the AI-assisted CSV import pipeline (analyze → stage → import / resolve conflicts) backed by `pgvector` learned column mappings, the shared `Microsoft.Extensions.AI` Gemini integration, Azure Table Storage staging, Akka.NET actors, the `contact-import-events` topic, and live SSE progress updates.

### Segmentation Service
**Port 5102 (HTTP) / 5103 (HTTPS)** · Cosmos DB + Elasticsearch + Redis · gRPC

Builds dynamic contact groups by evaluating AND/OR criteria trees against Elasticsearch, including contact fields, custom fields, and `TermsLookup` engagement queries against the `campaign-engagements` index. Exposes gRPC services (`ListSegmentContactsService.StreamSegmentContacts`, `GetSegmentService.GetSegment`) consumed by the Campaign Service to resolve recipients at send time.

**Supported criteria operations:** `Equals`, `NotEquals`, `Contains`, `GreaterThan`, `LessThan`, `HasOpenedCampaign`, `HasNotOpenedCampaign`, `HasClickedLink` (any link in campaign), `HasNotClickedLink` (any link in campaign), `HasClickedSpecificLink` (`CampaignId:LinkId`), `HasNotClickedSpecificLink` (`CampaignId:LinkId`), `HasFailedCampaignDelivery`

### Email Template Service
**Port 5104 (HTTP) / 5105 (HTTPS)** · SQL Server + Azure Blob Storage · gRPC

Stores template metadata in SQL Server and the rendered HTML + Unlayer design JSON (plus images and thumbnails) in Azure Blob Storage (`inboxHero-template-storage`). Generates thumbnails asynchronously via an in-process bounded `Channel` worker (`TemplateThumbnailWorker`) with SSRF-guarded Playwright rendering, supports the publish/unpublish lifecycle, publishes template events via a SQL outbox, and exposes a gRPC endpoint (`GetHtmlEmailTemplate`) used by the Campaign Service to retrieve compiled HTML for a campaign.

### Template Catalog Service
**Port 5116 (HTTP) / 5117 (HTTPS)** · PostgreSQL + Azure Blob Storage

Provides a global catalog of curated, pre-built Unlayer email templates categorized by industry and marketing objective. Stores metadata in PostgreSQL and design JSON + HTML in its own isolated Azure Blob Storage resource (`inboxHero-template-catalog-storage`) with copy-on-clone semantics into tenant workspaces (see [ADR 0009](docs/adr/0009-relational-database-strategy-and-template-catalog-isolation.md)). The AppHost adds a highlighted **Populate Template Catalog** dashboard command (`POST /api/catalog/seed`) that seeds starter templates from the repository on demand.

### Analytics Service
**Port 5106 (HTTP) / 5107 (HTTPS)** · PostgreSQL + Redis · Event Ingestion + Tracking + SSE + AI

Ingests `email-events` (`EmailSent`, `EmailFailed`) and `analytics-events` (`EmailOpened`, `LinkClicked`) with micro-batched Kafka consumers (`BatchAnalyticsEventsConsumer`, writing multi-row `INSERT ... VALUES ... ON CONFLICT ("Id") DO NOTHING`), plus campaign snapshots from `campaigns-events` (`CampaignStartedDomainEventHandler` + background `CampaignRecipientPersistenceWorker`, asynchronously bulk-loading `CampaignRecipients` via idempotent temp-table staging and Npgsql binary `COPY`), and aggregates them into campaign summaries and per-link analytics. Hosts the tracking endpoints (`GET /t/o/{campaignId}/{contactId}` open pixel, `GET /t/c/{linkId}` click redirect) that publish to `analytics-events`. PostgreSQL materialized views (`mv_campaign_summaries`, `mv_campaign_link_summaries`) are refreshed concurrently under PostgreSQL advisory-lock coordination (`pg_try_advisory_lock`), and live metrics are pushed to the Angular UI via SSE (`/api/analytics/campaigns/stream`, `/api/analytics/campaigns/{campaignId}/stream`).

Generates **Automated Campaign Executive Summaries** using the shared `Microsoft.Extensions.AI` `IChatClient` (Google Gemini with automatic `FallbackModels` failover) from `InboxHero.Shared.AI`. Summaries are queued in the background as campaigns complete, persisted in PostgreSQL, broadcast over SSE, and available on demand via `GET` / `POST /api/analytics/campaigns/{campaignId}/executive-summary` (authorized for `Analyst`, `CampaignManager`, and `TenantOwner`). When Gemini is not configured, endpoints degrade gracefully while still returning deterministic live metrics.

### Campaign Service
**Port 5108 (HTTP) / 5109 (HTTPS)** · SQL Server + Redis · gRPC

Manages the full campaign lifecycle: **Draft → Scheduled → Starting → Running → Completed** (also Paused, Cancelled, Failed). Links a campaign to a segment, a template, and sender configuration; resolves recipients and HTML via gRPC calls to the Segmentation and Email Template services; exposes the `ListCampaignsService` gRPC endpoint polled by the Campaign scheduler Function; caches execution data in Redis; publishes lifecycle events to `campaigns-events` via a SQL outbox; and consumes `email-events` to track delivery progress.

### Email Sending Service
**Port 5110 (HTTP) / 5111 (HTTPS)** · Akka.NET + Redis + Azure App Configuration + SMTP (Mailpit) · gRPC client

The high-throughput sending engine capable of dispatching 100k+ emails. Consumes `campaigns-events`; a `TenantCoordinatorActor` manages per-tenant state, a `CampaignCoordinatorActor` coordinates execution with single-flight backpressure and native `HMGET` Redis lookups, and a `RoundRobinPool` of `EmailSenderActor` workers (`EmailSending:SenderPoolSize` = 50 for SMTP, `EmailSending:Simulation:SenderPoolSize` = 250 for simulation) dispatches via MailKit with circuit-breaker protection. Simulation and throttling settings are bootstrapped into and read from Azure App Configuration (see [Email Delivery & Simulation Mode](#email-delivery--simulation-mode-azure-app-configuration)); in simulation mode, simulated engagement calls Analytics Service via the `TrackingSimulation` gRPC service. Each email is rendered with Fluid (Liquid) per-contact merge fields and HMAC-signed open/click tracking URLs before sending, and results are published to `email-events`.

### Engagement Projection Service
**Port 5112 (HTTP) / 5113 (HTTPS)** · Kafka + Elasticsearch · Event Projection

Internal event-processing service that consumes `analytics-events` (`EmailOpened`, `LinkClicked`) and `email-events` (`EmailSentEvent`, `EmailFailedEvent`) and projects them into Elasticsearch: `campaign-engagements` (per-campaign `sentIds`, `failedIds`, `openerIds`, `clickerIds`, and per-link `{campaignId:N}:{linkId:N}` `clickerIds`), `contact-campaign-interactions`, and `contact-link-clicks`. These indices power behavioral segmentation. No user-facing API.

### Tenant Management Service
**Port 5114 (HTTP) / 5115 (HTTPS)** · SQL Server + Keycloak Admin API

Owns the platform user lifecycle: invitations, tenant membership and role management, and Keycloak user provisioning. A `TenantOwner` creates an invitation; the service creates a Keycloak shadow user (`enabled = true`, `emailVerified = true`, `requiredActions = ["UPDATE_PASSWORD"]`), stores a 72-hour single-use token, optionally starts Keycloak's hosted password-setup email flow (`POST /api/tenant-management/invitations/start-hosted-password-setup`), and assigns `/tenants/{tenantId}/{role}` group memberships when the invitation is accepted. It is the only service that calls the Keycloak Admin API (requires the `keycloak-admin-client-secret` parameter) and exposes `GET /api/tenant-management/admin/tenants` (via the gateway) for the `PlatformAdmin` tenant selector.

> **Distinct from ContactManagementApi**: this service manages *platform users* (people operating InboxHero), not *marketing contacts* (email recipients).

### Azure Functions

An isolated-worker Function app built with `Azure.Functions.Sdk` (pinned in `global.json`):

| Project | Function | Trigger | Purpose |
|---|---|---|---|
| `InboxHero.AzureFunctions` (port 7071) | `PublishContactsEvents` | Cosmos DB change feed | Relays Contact outbox documents to Kafka `contact-events` |
| `InboxHero.AzureFunctions` | `PublishSegmentEvents` | Cosmos DB change feed | Relays Segment outbox documents to Kafka `segment-events` |
| `InboxHero.AzureFunctions` | `SyncContactsHttpStarter` (+ orchestrator/activities) | HTTP `POST maintenance/sync-contacts[?tenantId=]` | Durable re-sync of contacts into Elasticsearch via the Contact Management `ContactExport` gRPC stream |
| `InboxHero.AzureFunctions` | `RebuildEngagementHttpStarter` (+ orchestrator/activities) | HTTP `POST maintenance/rebuild-engagement[?tenantId=]` | Durable rebuild of Elasticsearch engagement indices via the Analytics `EngagementExport` gRPC stream |

---

## Technology Stack

### Backend

| Layer | Technology |
|---|---|
| Runtime | .NET 11 (`net11.0`, set in `Directory.Build.props`) / ASP.NET Core Minimal APIs, C# 15, runtime-async |
| Orchestration | .NET Aspire 17.0 (`Aspire.Hosting.*` 17.0.0; Keycloak hosting 17.0 preview; Elasticsearch integration 13.3) |
| Architecture | DDD · CQRS · Vertical Slice · Outbox Pattern |
| AI Integration | `Microsoft.Extensions.AI` 11.0 (`IChatClient` / `IEmbeddingGenerator`, Google Gemini) |
| Messaging | Apache Kafka (`Confluent.Kafka` 2.16) |
| Actor System | Akka.NET 1.5 + `Akka.Hosting` |
| CQRS Bus | MediatR 15 |
| ORM | Entity Framework Core 11 (SQL Server, Cosmos DB, Npgsql 11 + `Pgvector.EntityFrameworkCore`) |
| Inter-service RPC | gRPC (`Grpc.AspNetCore` 2.85) |
| Reverse Proxy | YARP 2.3 + `Scalar.AspNetCore` 3.3 |
| Email | MailKit / MimeKit 5 + Fluid 3 (Liquid templates) |
| Serverless | Azure Functions isolated worker 2.x (`Azure.Functions.Sdk` 1.1.0, Durable Task) |
| Package Management | Central Package Management (`Directory.Packages.props`) |

### Databases & Storage

| Store | Used By |
|---|---|
| Azure Cosmos DB (emulator, NoSQL) | Contact Management, Segmentation |
| SQL Server | Campaign Service, Email Template Service, Tenant Management Service |
| PostgreSQL 17 (`pgvector/pgvector:pg17`) | Analytics Service (materialized views & executive summaries), Template Catalog Service, Contact Management API (learned CSV column embeddings) |
| Azure Blob Storage (Azurite) | Email template HTML + design JSON, images, thumbnails; Template Catalog assets |
| Azure Table Storage (Azurite) | Contact Management API (CSV import row staging) |
| Redis | Campaign execution cache, Email Sending lookups, analytics live metrics & SSE backplane, Contact & Segment export/import SSE coordination |
| Elasticsearch | Contact search (`contacts-*`), engagement indices, segment evaluation |
| Azure App Configuration (emulator) | Email Sending Service (delivery simulation & throttling) |

### Frontend (`src/Web/InboxHero.Web`)

| Technology | Version |
|---|---|
| Angular (standalone components, signals, zoneless change detection) | 22.3 |
| Angular Material / CDK | 22.3 |
| Angular CLI / `@angular/build` | 22.3 |
| TypeScript | 6.0 |
| RxJS | 7.8 |
| Unit testing | Vitest 5 + jsdom via `@angular/build:unit-test` |
| Email Editor | `angular-email-editor` 15 (Unlayer) |
| OIDC Client | `angular-auth-oidc-client` 22 |

### Identity & Security

| Technology | Purpose |
|---|---|
| Keycloak (`inboxhero` realm, imported from `keycloak/realm-export.json`) | OIDC Identity Provider — JWT issuance, user management, group-based tenancy |
| `Keycloak.AuthServices` 3.0 | .NET JWT Bearer validation + Keycloak-specific claims mapping and authorization |
| `angular-auth-oidc-client` | Angular OIDC client — login, token refresh, silent renew |

### RBAC

| Role | Scope | Permissions |
|---|---|---|
| `PlatformAdmin` | Global (realm role) | System-wide admin, all tenants |
| `TenantOwner` | Tenant | Full tenant control, invite/remove users, campaigns, analytics |
| `CampaignManager` | Tenant | Create, schedule, pause, resume, cancel campaigns; view analytics & generate AI executive summaries |
| `TemplateDesigner` | Tenant | Create, edit, publish templates and image assets |
| `ContactManager` | Tenant | Import and manage contact lists |
| `Analyst` | Tenant | View analytics dashboards and generate/regenerate AI campaign executive summaries |

> **Note**: [`keycloak/README.md`](keycloak/README.md) is authoritative for the current `/tenants/{tenantId}/{role}` `groups` claim model.

### Observability & Dev Tooling

- **OpenTelemetry** — distributed tracing, metrics, and structured logs across all services (OTLP exporter to the Aspire dashboard)
- **Kibana** 8.14 — Elasticsearch index explorer (port 5601)
- **Kafka UI** — topic browser (port 8080)
- **RedisInsight** — cache browser (port 5540)
- **PgWeb** — PostgreSQL explorer (port 8082)
- **Cosmos DB Data Explorer** — enabled on the Cosmos DB emulator (gateway port 8081)
- **Mailpit** — SMTP sink (port 1025) + email preview UI (port 8025)

---

## Project Structure

```
InboxHero/
├── .github/workflows/
│   ├── sonarcloud.yml                 # CI: backend build, test, coverage & SonarCloud scan
│   └── frontend-ci.yml                # CI: Angular production build & Vitest unit tests
├── keycloak/                          # Realm export, login theme, Keycloak docs
├── src/
│   ├── Aspire/
│   │   ├── InboxHero.AppHost          # Orchestration: services, infra, tooling, seed commands
│   │   ├── InboxHero.ServiceDefaults  # OpenTelemetry, health checks, service discovery, resilience
│   │   └── InboxHero.Shared.Aspire    # Shared resource names, Kafka topic names, Aspire extensions
│   ├── Services/
│   │   ├── InboxHero.ApiGateway                     # YARP reverse proxy + JWT validation + Scalar/OpenAPI aggregation
│   │   ├── InboxHero.ContactManagementApi           # Contacts, custom fields, Elasticsearch indexing, AI CSV import
│   │   ├── InboxHero.SegmentationService            # Dynamic & engagement-driven segments
│   │   ├── InboxHero.EmailTemplateService           # Tenant templates, images, thumbnails (SQL Server + Blob)
│   │   ├── InboxHero.TemplateCatalogService         # Global curated starter template catalog
│   │   ├── InboxHero.CampaignService                # Campaign lifecycle & scheduling
│   │   ├── InboxHero.EmailSendingService            # Akka.NET high-throughput sender (SMTP / simulation)
│   │   ├── InboxHero.AnalyticsService               # Event aggregation, tracking, SSE live metrics & AI summaries
│   │   ├── InboxHero.EngagementProjectionService    # Kafka → Elasticsearch engagement projections
│   │   ├── InboxHero.TenantManagementService        # Platform users, invitations, tenant memberships
│   │   └── InboxHero.AzureFunctions                 # Cosmos outbox relays + durable maintenance jobs
│   ├── Shared/
│   │   ├── InboxHero.Grpc.Contracts        # Centralized production gRPC .proto contracts
│   │   ├── InboxHero.Shared.AI             # Shared Gemini IChatClient & embedding generator
│   │   ├── InboxHero.Shared.AspNetCore     # Auth, tenant middleware, endpoints, exceptions, validation, SSE hub
│   │   ├── InboxHero.Shared.Contracts      # Domain events, OutboxMessage, and inter-service contracts
│   │   ├── InboxHero.Shared.Ef             # EF Core migrations, interceptors, outbox interface, DbExceptionHelper
│   │   ├── InboxHero.Shared.Ef.Cosmos      # Cosmos EF Core query & outbox configuration helpers
│   │   ├── InboxHero.Shared.Ef.Relational  # Relational outbox processors & cleaners
│   │   ├── InboxHero.Shared.Ef.SqlServer   # SQL Server outbox entity configuration
│   │   ├── InboxHero.Shared.ElasticSearch  # Elasticsearch index ensurer, registration, and rebuild helpers
│   │   ├── InboxHero.Shared.Kernel         # DDD base classes (Entity, AggregateRoot, DomainEvent, etc.)
│   │   ├── InboxHero.Shared.Messaging      # Kafka consumers/handlers and outbox event type resolver
│   │   └── InboxHero.Shared.Storage        # Azure Blob helpers and async export infrastructure
│   └── Web/
│       └── InboxHero.Web               # Angular 22 SPA
├── tests/
│   ├── Services/                       # One xUnit test project per service (9 projects)
│   └── Shared/InboxHero.Shared.Tests   # Shared infrastructure & kernel tests
├── Directory.Build.props               # net11.0, analyzers, warnings-as-errors, SonarAnalyzer
├── Directory.Packages.props            # Central NuGet package versions
├── InboxHero.sln                       # Full solution (includes InboxHero.Web.esproj for Visual Studio)
├── InboxHero.Backend.slnf              # Backend-only solution filter used by CI
├── AGENTS.md                           # Workspace conventions for contributors & AI agents
└── global.json                         # MSBuild SDK pin (Azure.Functions.Sdk)
```

---

## Getting Started

### Prerequisites

| Tool | Version |
|---|---|
| [.NET SDK](https://dotnet.microsoft.com/download) | 11.0 (all projects target `net11.0`) |
| [Aspire CLI](https://aspire.dev) | 17.x (recommended) |
| [Node.js](https://nodejs.org) | 22 LTS (same as CI) |
| [Docker Desktop](https://www.docker.com/products/docker-desktop/) | latest |
| [Azure Functions Core Tools](https://learn.microsoft.com/en-us/azure/azure-functions/functions-run-local) | v4 |

> All infrastructure (Kafka, Cosmos DB emulator, SQL Server, PostgreSQL + `pgvector`, Elasticsearch, Redis, Azurite, App Configuration emulator, Keycloak, Mailpit) is started automatically by .NET Aspire as Docker containers with persistent volumes.

### Install Aspire Tooling

```bash
dotnet tool install -g Aspire.Cli
```

### Restore dependencies

```bash
# Backend (restore the Function app explicitly to avoid AZFW0108 from Azure.Functions.Sdk)
dotnet restore InboxHero.Backend.slnf
dotnet restore src/Services/InboxHero.AzureFunctions/InboxHero.AzureFunctions.csproj

# Frontend
npm --prefix src/Web/InboxHero.Web install
```

### Configure AppHost secrets

| Aspire parameter | Required | Purpose |
|---|---|---|
| `keycloak-admin-client-secret` | Yes | Client secret used by Tenant Management to call the Keycloak Admin API |
| `gemini-api-key` | No | Google Gemini API key for AI executive summaries and CSV column mapping |

Set them with .NET user secrets (or enter them when prompted in the Aspire dashboard):

```bash
dotnet user-secrets set "Parameters:keycloak-admin-client-secret" "<secret>" --project src/Aspire/InboxHero.AppHost
dotnet user-secrets set "Parameters:gemini-api-key" "<your-gemini-api-key>" --project src/Aspire/InboxHero.AppHost
```

---

## Running the App

Start the full stack from the AppHost:

```bash
# Using the Aspire CLI
aspire run --project src/Aspire/InboxHero.AppHost

# Or using the .NET CLI
dotnet run --project src/Aspire/InboxHero.AppHost
```

The Aspire dashboard opens automatically and shows all resources, logs, traces, and metrics. Once everything is healthy:

| URL | Description |
|---|---|
| `http://localhost:4200` | Angular Web UI (Angular dev server runs on 4201 behind the Aspire proxy) |
| `http://localhost:5000/scalar/v1` | Interactive API docs (Scalar) via the API Gateway |
| `http://localhost:18080` | Keycloak Admin Console |
| `http://localhost:8025` | Mailpit — view emails sent in SMTP mode |
| `http://localhost:8080` | Kafka UI |
| `http://localhost:8082` | PgWeb — PostgreSQL explorer |
| `http://localhost:5601` | Kibana (Elasticsearch) |
| `http://localhost:5540` | RedisInsight |

Fixed infrastructure ports: Kafka `9092`, Elasticsearch `9200`, Redis `6379`, SQL Server `1433`, PostgreSQL `5432`, Cosmos DB emulator gateway `8081`, Mailpit SMTP `1025`, Azure Functions `7071` / `7072`.

### Aspire Dashboard Commands

| Resource | Command | What it does |
|---|---|---|
| `inboxhero-tenantmanagementservice` | **Seed Demo Tenant (Interactive)** | Creates a demo tenant with Keycloak role groups, assigns the seeded `owner` user as `TenantOwner`, and seeds 5 custom fields, Bogus contacts (up to 250,000), and 3 segments via gRPC *(Development only)* |
| `inboxhero-contactmanagement` | **Seed Contacts (Interactive)** | Seeds custom fields and contacts into a selected tenant *(Development only)* |
| `inboxhero-segmentationservice` | **Seed Demo Segments** | Seeds 3 predefined segments for a selected tenant *(Development only)* |
| `inboxhero-templatecatalogservice` | **Populate Template Catalog** | Seeds curated Unlayer starter templates into Blob Storage and PostgreSQL (`POST /api/catalog/seed`; anonymous in `Development`, `PlatformAdmin` otherwise) |

### Frontend Runtime Configuration (`/assets/config.json`)

The Angular SPA (`src/Web/InboxHero.Web`) loads `/assets/config.json` at startup before initializing OIDC authentication so production container deployments can configure `apiUrl` and `keycloakUrl` without rebuilding the frontend bundle (for example, by mounting a file at `/usr/share/nginx/html/assets/config.json`):

```json
{
  "apiUrl": "/api",
  "keycloakUrl": "https://auth.example.com"
}
```

In local development, `public/assets/config.json` is `{}` so compile-time defaults from `src/environments/environment.ts` apply unchanged.

### Optional AI Configuration (Google Gemini)

AI-powered features — **Automated Campaign Executive Summaries** (`AnalyticsService`) and **AI-Assisted CSV Column Mapping** (`ContactManagementApi`) — share the `Microsoft.Extensions.AI` Gemini integration in `InboxHero.Shared.AI`.

- Configure the `gemini-api-key` parameter (injected as `Gemini__ApiKey`) as shown above.
- Optionally override the model via the AppHost `Gemini:Model` configuration value (injected as `Gemini__Model`, defaults to `gemini-3.8-flash`).
- If no API key is configured, both services degrade gracefully (deterministic metrics and fallback column mappings) without affecting core workflows.

### Email Delivery & Simulation Mode (Azure App Configuration)

By default, `EmailSendingService` delivers real emails over SMTP to the local **Mailpit** container (`Smtp:Host` / `Smtp:Port`, injected by the AppHost; `Smtp:ConnectTimeoutMs` defaults to `10000`). For high-throughput testing (100k+ recipients) without opening SMTP sockets to Mailpit, you can toggle **Simulation Mode** and optional **Simulated Engagement** at runtime.

Under Aspire, the AppHost runs the **Azure App Configuration Emulator** (`appconfig`, persisted in the `inboxHero-appconfig` volume). On startup in `Development` (or when `AppConfiguration:BootstrapDefaults` is explicitly set to `true`), `AppConfigurationBootstrapHostedService` seeds the default feature flags and `EmailSending:*` keys below without overwriting existing values (`HTTP 412` is preserved):

#### Feature Flags (`Microsoft.FeatureManagement`)

| Feature Flag | Default | Effect |
|---|---|---|
| `SimulateEmailDelivery` | `false` | `false` = real SMTP/Mailpit delivery. `true` = uses `SimulatedEmailSmtpClient` (skips SMTP sockets while still rendering Fluid HTML, signing tracking URLs, and publishing `EmailSent`/`EmailFailed` events to Kafka `email-events`) |
| `SimulateEngagement` | `false` | Only active when `SimulateEmailDelivery` is also `true`. Generates realistic simulated opens and link clicks via Analytics Service's `TrackingSimulation` gRPC endpoint (mapped in `Development` only) |

#### Configuration Keys (`EmailSending` section)

| Key | App Config Default | Description |
|---|---|---|
| `EmailSending:SenderPoolSize` | `50` *(fallback `3` in `appsettings.Development.json`)* | `EmailSenderActor` pool size in real SMTP mode |
| `EmailSending:BatchSize` | `250` *(fallback `20` in `appsettings.Development.json`)* | Contacts claimed per Redis batch in real SMTP mode |
| `EmailSending:Simulation:SenderPoolSize` | `250` | `EmailSenderActor` pool size in simulation mode |
| `EmailSending:Simulation:BatchSize` | `1000` | Contacts claimed per Redis batch in simulation mode |
| `EmailSending:Simulation:LatencyMs` | `0` | Artificial per-email send delay in milliseconds (`0` = no delay) |
| `EmailSending:Simulation:FailureRate` | `0.02` | Simulated SMTP bounce probability (`0.0`–`1.0`; e.g. `0.02` = 2% random `550`/`554`/`552` bounces) |
| `EmailSending:Simulation:OpenRate` | `0.35` | Probability (`0.0`–`1.0`) that a delivered email generates 1–3 simulated opens when `SimulateEngagement` is enabled |
| `EmailSending:Simulation:ClickRate` | `0.12` | Probability (`0.0`–`1.0`) that an **opened** email containing links generates clicks on up to 2 distinct links |
| `EmailSending:Sentinel` | `1` | Sentinel key watched by Azure App Configuration; change its value to reload `EmailSending:*` keys without restarting |

#### How to Toggle & Tune

- **With Aspire (Azure App Configuration Emulator)**:
  1. Open the **`appconfig`** endpoint from the Aspire dashboard.
  2. In **Feature Manager**, enable `SimulateEmailDelivery` (and optionally `SimulateEngagement`). Feature flags refresh automatically every **5 seconds**.
  3. In **Configuration Explorer**, edit any `EmailSending:*` key, then change **`EmailSending:Sentinel`** (for example, `1` → `2`) so `EmailSendingService` refreshes all `EmailSending:*` settings on the next 5-second poll (and before the next campaign starts).
  4. Mode and settings are snapshotted per campaign when `CampaignCoordinatorActor` starts a campaign, so updates apply to newly started campaigns.
- **Without App Configuration (standalone `appsettings` / environment variables)**:
  When `ConnectionStrings:appconfig` is not set, `EmailSendingService` falls back to `src/Services/InboxHero.EmailSendingService/appsettings.Development.json` and standard .NET configuration providers. You can configure simulation via `FeatureManagement` and `EmailSending` JSON sections or environment variables (for example, `FeatureManagement__SimulateEmailDelivery=true`, `FeatureManagement__SimulateEngagement=true`, `EmailSending__Simulation__FailureRate=0.05`).

---

## Running Tests

### Backend

The backend has 10 xUnit test projects (360+ test methods) using **xUnit**, **FluentAssertions**, and **NSubstitute**. Run them against the backend solution filter in Release, exactly like CI:

```bash
dotnet build InboxHero.Backend.slnf -c Release
dotnet test InboxHero.Backend.slnf -c Release --no-build
```

Collect OpenCover coverage (the format SonarCloud consumes):

```bash
dotnet test InboxHero.Backend.slnf -c Release --no-build --collect:"XPlat Code Coverage;Format=opencover"
```

Run a single test project:

```bash
dotnet test tests/Shared/InboxHero.Shared.Tests/InboxHero.Shared.Tests.csproj
```

### Frontend

Angular unit tests run on **Vitest** (jsdom) through the `@angular/build:unit-test` builder:

```bash
npm --prefix src/Web/InboxHero.Web test -- --watch=false
npm --prefix src/Web/InboxHero.Web run build
```

---

## CI & Code Quality

The [`SonarCloud Analysis`](.github/workflows/sonarcloud.yml) workflow runs on pushes to `master` and on pull requests (`ubuntu-latest`), skipping docs/Markdown-only changes (`**/*.md`, `docs/**`):

1. Sets up .NET `11.0.x`, Java 21 (SonarScanner), and Node.js 22; caches NuGet, Sonar, and scanner packages.
2. Authenticates to SonarQube Cloud with tokenless OIDC (`SonarSource/sonarqube-auth-action`, `id-token: write`).
3. Restores `InboxHero.Backend.slnf` (excludes `InboxHero.Web.esproj`), explicitly restores both Azure Functions projects, then builds with `-c Release --no-restore`.
4. Runs `dotnet test InboxHero.Backend.slnf -c Release --no-build --collect:"XPlat Code Coverage;Format=opencover"` and submits results to SonarCloud project `jorjbotezat_InboxHero` (coverage excludes `src/Web/**`; analysis excludes migrations, `node_modules`, and `dist`).

The [`Frontend CI`](.github/workflows/frontend-ci.yml) workflow runs on pushes to `master` and pull requests touching `src/Web/InboxHero.Web/**` (`ubuntu-latest`):

1. Sets up Node.js 22 with npm cache (`src/Web/InboxHero.Web/package-lock.json`).
2. Runs `npm --prefix src/Web/InboxHero.Web ci`, `npm --prefix src/Web/InboxHero.Web run build`, and `npm --prefix src/Web/InboxHero.Web test -- --watch=false`.

Quality rules:

- The SonarCloud quality gate requires **≥ 80% coverage on new code** — add unit tests for every new or extracted helper.
- All third-party GitHub Actions are pinned to full 40-character commit SHAs (Sonar `githubactions:S7637`).
- `Directory.Build.props` enables warnings-as-errors, `EnforceCodeStyleInBuild`, latest .NET analyzers, and `SonarAnalyzer.CSharp` (e.g. `S138` method length).
- Before opening a PR, run the local SonarQube CLI checks described in [`AGENTS.md`](AGENTS.md) (secrets scan, changed-file analysis) and verify `dotnet test` plus the Angular build.

---

## First-Time Setup (Users & Tenants)

Keycloak auto-imports the `inboxhero` realm from [`keycloak/realm-export.json`](keycloak/realm-export.json) on first run, including the `PlatformAdmin` realm role, the group-membership mapper that emits `/tenants/{tenantId}/{role}` paths into the `groups` claim, the custom login theme, and two development users. See [`keycloak/README.md`](keycloak/README.md) for full realm details.

### Quick start (development)

1. Start the app and open `http://localhost:4200`.
2. Sign in as the seeded **`admin`** user (`PlatformAdmin`, global access) — development credentials are listed in [`keycloak/README.md`](keycloak/README.md#seed-users).
3. In the Aspire dashboard, run **Seed Demo Tenant (Interactive)** on `inboxhero-tenantmanagementservice`. It creates a tenant, provisions its role groups in Keycloak, makes the seeded **`owner`** user its `TenantOwner`, and seeds demo contacts and segments.
4. Sign in as `owner` (or switch tenants as `admin`) to use the tenant.

> The Keycloak Admin Console (`http://localhost:18080`) uses the bootstrap admin generated by Aspire: username `admin`, password from the `keycloak-password` parameter shown in the Aspire dashboard.

### Inviting team members

Tenant roles are Keycloak groups at `/tenants/{tenantId}/{role}` — do not create tenant groups or user attributes by hand. A `TenantOwner` invites users through the Team page in the UI or the API (via Scalar at `/scalar/v1`):

```http
POST /api/tenant-management/invitations
Authorization: Bearer {tenantOwnerJwt}
X-Tenant-Id: {tenantId}
Content-Type: application/json

{
  "inviteeEmail": "designer@example.com",
  "roles": ["TemplateDesigner"]
}
```

The service creates a Keycloak shadow user (`enabled = true`, `emailVerified = true`, `requiredActions = ["UPDATE_PASSWORD"]`), stores a 72-hour single-use token, and returns an acceptance link to share with the invitee:

```
http://localhost:4200/auth/accept-invitation?token={invitationToken}
```

When the invitee opens the link, if password setup is needed, `POST /api/tenant-management/invitations/start-hosted-password-setup` triggers Keycloak's hosted `UPDATE_PASSWORD` email flow. On acceptance, the service validates the token (not expired, not consumed) and password setup, assigns the requested `/tenants/{tenantId}/{role}` group memberships in Keycloak, and marks the invitation as accepted. The user then sees the tenant in the tenant selector.

| Role | Capabilities |
|---|---|
| `TenantOwner` | Full tenant control, invite/remove users, campaigns, analytics |
| `CampaignManager` | Create, schedule, pause, resume, and cancel campaigns; view analytics & generate AI executive summaries |
| `TemplateDesigner` | Create and publish email templates |
| `ContactManager` | Import and manage contact lists |
| `Analyst` | View analytics dashboards and generate/regenerate AI campaign executive summaries |

---

## Kafka Topics

Topic names are defined in [`TopicNames.cs`](src/Aspire/InboxHero.Shared.Aspire/TopicNames.cs) and created by the AppHost at startup. `*-dlq` topics receive messages that consumers fail to process.

| Topic | Producer | Consumers |
|---|---|---|
| `contact-events` | Azure Functions (`PublishContactsEvents`, Cosmos change feed) | Contact Management (Elasticsearch indexer) |
| `contact-import-events` | Contact Management (CSV import job dispatcher) | Contact Management (import actors) |
| `segment-events` | Azure Functions (`PublishSegmentEvents`, Cosmos change feed) | — |
| `template-events` | Email Template Service (SQL outbox) | — *(consumed by external subscribers)* |
| `campaigns-events` | Campaign Service (SQL outbox), Campaign Azure Functions (scheduler) | Campaign Service, Email Sending, Analytics (campaign snapshots) |
| `email-events` | Email Sending Service | Campaign Service, Analytics, Engagement Projection |
| `analytics-events` | Analytics Service (open/click tracking) | Analytics, Engagement Projection |
| `email-dead-letter` | Reserved for Email Sending dead letters | — |
| `contact-events-dlq`, `contact-import-events-dlq`, `segment-events-dlq`, `template-events-dlq`, `campaigns-events-dlq`, `email-events-dlq`, `analytics-events-dlq` | Consumers (on processing failure) | — |

---

## API Gateway & Documentation

All client traffic flows through the YARP API Gateway on port **5000** (HTTP) / **5001** (HTTPS):

| Prefix | Backend Service |
|---|---|
| `/api/contacts` | Contact Management API |
| `/api/segments` | Segmentation Service |
| `/api/templates` | Email Template Service |
| `/api/images` | Email Template Service (anonymous/public route used by the email editor and rendered emails) |
| `/api/catalog` | Template Catalog Service |
| `/api/campaigns` | Campaign Service |
| `/api/analytics` | Analytics Service |
| `/api/t` | Analytics Service (anonymous/public open & click tracking route, IP rate-limited at 120 req/min) |
| `/t` | Analytics Service (short anonymous/public tracking alias rewritten to `/api/t/*`, IP rate-limited at 120 req/min) |
| `/api/exports/{area}/{jobId}/download` | API Gateway (anonymous HMAC-signed async export downloads, IP rate-limited at 30 req/min) |
| `/api/tenant-management/invitations` | Tenant Management Service (anonymous route for invitation preview/password setup/accept, IP rate-limited at 15 req/min; rewritten to `/api/invitations`) |
| `/api/tenant-management` | Tenant Management Service (rewritten to `/api/*`) |
| `/openapi/{service}` | Per-service OpenAPI documents (`contacts`, `segments`, `templates`, `catalog`, `campaigns`, `analytics`, `tenant-management`) |

In `Development`, the gateway serves the aggregated OpenAPI document at `/openapi/v1.json` (applying YARP `PathPattern` rewrites and prefixing nested `$ref` schema pointers per service) and the interactive Scalar UI at `/scalar/v1`. Health probes (`/health` and `/alive`) are mapped unconditionally with `.AllowAnonymous()` across all services and the API Gateway for Kubernetes / Azure Container Apps readiness and liveness probes.

### Production Database Migrations

All database-backed services (`AnalyticsService`, `CampaignService`, `EmailTemplateService`, `TemplateCatalogService`, `TenantManagementService`, `ContactManagementApi`, and `SegmentationService`) share `DatabaseMigrationExtensions` (`InboxHero.Shared.Ef`), which **fails fast** on migration errors instead of swallowing exceptions:

- **Development**: Migrations / container initialization run automatically on startup.
- **Init-container / CI migration job (recommended for production)**: Pass `--migrate` to run migrations and exit cleanly with code `0` (or non-zero on failure) without starting the HTTP server:
  ```bash
  dotnet InboxHero.CampaignService.dll --migrate
  ```
- **Opt-in startup migrations in production**: Set `Database:RunMigrationsOnStartup=true` (environment variable `Database__RunMigrationsOnStartup=true`) to apply migrations automatically before serving traffic.

---

## Roadmap

- [x] **Authentication & RBAC** — Keycloak OIDC with tenant-scoped roles, user invitations, and tenant switcher (PRs #36–#56)
- [x] **Contact Custom Fields** — Dynamic tenant-scoped field definitions and contact values (PR #60)
- [x] **Template Catalog & Thumbnails** — Curated starter email templates and automated thumbnail generation (PRs #58, #59, #61)
- [x] **High-Throughput Campaign Engine & Simulation** — 100k+ streaming, Redis multi-key optimizations, backpressure guards, and Azure App Configuration simulation rate controls (PR #62)
- [x] **Real-Time Analytics Refresh** — SSE live dashboard metrics and PostgreSQL advisory-lock materialized view refresh (PR #68)
- [x] **AI-Assisted CSV Contact Import** — Bulk CSV import with Azure Table Storage staging, PostgreSQL `pgvector` learned column mappings, Akka.NET actors, and SSE progress (PRs #73, #74)
- [x] **.NET 11 & Aspire 17.0 Modernization** — Solution upgraded to .NET 11, `Azure.Functions.Sdk`, and .NET Aspire 17.0 (PR #75)
- [x] **Automated Campaign Executive Summaries** — `Microsoft.Extensions.AI` (`IChatClient` + Google Gemini) campaign insights, recommendations, SSE live updates, and Angular AI Executive Summary card (Issue #70)
- [x] **Engagement-Driven Segmentation** — Dynamic segments from finished campaigns (`HasOpenedCampaign`, `HasNotOpenedCampaign`, `HasClickedLink` any/specific URL, `HasNotClickedLink`, `HasFailedCampaignDelivery`) created from Campaign Analytics or the Segment Builder (Issue #69)
- [ ] **Campaign A/B Testing** — Split audience between template variants and compare results
- [ ] **Webhooks** — Notify external systems on campaign completion, bounces, or unsubscribes
- [x] **Async Streaming Data Exports (CSV & Excel)** — Background CSV exports for contacts and segments plus multi-sheet Excel exports for campaign analytics via Azure Blob Storage, SSE progress, and 15-minute HMAC-signed downloads (ADR 0007)
- [ ] **Subscription Preferences Center** — Self-service unsubscribe and topic preferences
- [ ] **Campaign Approval Workflow** — Require a second reviewer before a campaign can be scheduled
- [ ] **API Key Management** — Issue and revoke per-tenant API keys for programmatic access
- [ ] **GDPR / CCPA Compliance** — Right-to-erasure, consent tracking, and data-export flows
- [ ] **Predictive Send-Time Optimization** — ML model to recommend the best send time per contact
- [ ] **AI-Powered Segmentation** — Natural language criteria builder backed by an LLM
- [ ] **Template Marketplace** — Community-contributed templates on top of the curated catalog
- [ ] **Cost Reporting** — Per-tenant send volume and estimated cost dashboards
- [ ] **Plugin System** — Extensible segmentation criteria via a plug-in interface
