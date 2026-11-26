# InboxHero

**InboxHero** is a cloud-native, distributed **Email Marketing Platform** built with **.NET Aspire** and **Angular**. It lets teams manage contacts, build dynamic segments, design email templates with a visual editor, run campaigns at scale, and track results in real time — all backed by an event-driven microservices architecture.

---

## Table of Contents

- [Features](#features)
- [Architecture](#architecture)
- [Services](#services)
- [Technology Stack](#technology-stack)
- [Project Structure](#project-structure)
- [Getting Started](#getting-started)
- [Running the App](#running-the-app)
- [Running Tests](#running-tests)
- [First-Time Setup (Users & Tenants)](#first-time-setup-users--tenants)
- [Kafka Topics](#kafka-topics)
- [API Gateway & Documentation](#api-gateway--documentation)
- [Roadmap](#roadmap)

---

## Features

- **Contact Management & AI-Assisted CSV Import** — Create, update, delete, and search contacts with dynamic **Custom Fields** per tenant, full-text search powered by Elasticsearch, and AI-assisted CSV bulk import using Azure Table Storage staging, PostgreSQL `pgvector` learned column mappings, Akka.NET actors, and SSE progress streaming.
- **Dynamic Segmentation** — Build smart contact groups with AND/OR criteria (equals, contains, greater-than, etc.) evaluated against Elasticsearch indexes.
- **Email Template Editor & Catalog** — Design responsive emails with a visual WYSIWYG editor (Unlayer-compatible), browse a pre-built **Template Catalog**, and generate automatic template thumbnails stored in Azure Blob Storage.
- **Campaign Lifecycle** — Create campaigns in Draft, schedule them, monitor them through Running → Completed. Supports Pause, Resume, and Cancel.
- **High-Throughput Email Sending (100k+ Scale)** — Akka.NET actor pool (50 workers) with single-flight backpressure, gRPC recipient streaming, bulk Redis multi-key operations, and dynamic throttling/simulated delivery rates configured via Azure App Configuration.
- **Demo Data Seeding** — One-click seeding of realistic tenants, contacts, segments, templates, and campaign history directly from the Aspire dashboard.
- **Open & Click Tracking** — Pixel-based open tracking and signed redirect URLs for link-click tracking.
- **Real-Time Analytics & AI Executive Summaries** — Live campaign metrics streamed via Server-Sent Events (SSE), aggregated summaries backed by PostgreSQL materialized views (coordinated with PostgreSQL advisory locks), and automated **AI Campaign Executive Summaries** powered by `Microsoft.Extensions.AI` (`IChatClient` with Google Gemini) surfacing verdicts, engagement highlights, link takeaways, and prioritized recommendations directly in the Angular campaign analytics dashboard.
- **Authentication & RBAC** — Keycloak 26 OIDC with JWT validation, six tenant-scoped roles (`TenantOwner`, `CampaignManager`, `TemplateDesigner`, `ContactManager`, `Analyst`), a global `PlatformAdmin` realm role, and a tenant switcher UI.
- **Multi-Tenancy** — Tenant ID propagated via `X-Tenant-Id` header; `TenantMiddleware` validates the header and sets up tenant context. Membership validation is enforced by `TenantRoleHandler` (authorization policy).
- **Invitation Workflow** — `TenantOwner` invites users via email; `TenantManagementService` provisions them in Keycloak with a 72-hour single-use token.
- **Reliable Event Publishing** — Outbox Pattern guarantees at-least-once delivery of domain events to Kafka.
- **API Gateway** — Single YARP-based entry point with JWT validation, aggregated OpenAPI docs via Scalar UI.

---

## Architecture

InboxHero is an **event-driven microservices** application following **Domain-Driven Design (DDD)**, **CQRS**, **Vertical Slice Architecture**, and the **Outbox Pattern**.

```
┌─────────────────────────────────────────────────────────────────────┐
│                           Angular Web UI                            │
│                          (Port 4200)                                │
└────────────────────────────────┬────────────────────────────────────┘
                                 │ OIDC (login redirect)
                     ┌───────────┴──────────┐
                     │      Keycloak IdP    │
                     │   (Port 18080)       │
                     └───────────┬──────────┘
                                 │ Bearer JWT
┌────────────────────────────────▼────────────────────────────────────┐
│                         YARP API Gateway                            │
│                  JWT validation · /api/* routes                     │
└──┬──────────┬──────────┬──────────┬──────────┬──────────┬──────────┘
   │          │          │          │          │          │
   ▼          ▼          ▼          ▼          ▼          ▼
Contact   Segment   Template   Campaign  Email      Analytics
  API      Service   Service    Service  Sending    Service
Cosmos DB Cosmos DB  SQL Srv   SQL Srv   (Akka.NET) PostgreSQL
   +ES       +ES     +Blob      +Redis    +Redis     +Redis
   │          │          │          │          │          │
   └──────────┴──────────┴──────────┴──────────┴──────────┘
                              │ Apache Kafka
                    (domain events on named topics)
                              │
               ┌──────────────┴──────────────┐
               │       Azure Functions        │
               │  Outbox Relays + Scheduling  │
               └─────────────────────────────┘

### Core Patterns

| Pattern | Where Used |
|---|---|
| **Outbox Pattern** | Contact, Template, and Campaign services; ensures domain events reach Kafka atomically |
| **CQRS + MediatR** | Every feature is a command or query handler behind a `IRequest<T>` |
| **Vertical Slice Architecture** | Each feature lives in its own folder with its own endpoint, handler, request, and response |
| **Domain-Driven Design** | Aggregate roots (`Contact`, `Segment`, `EmailTemplate`, `Campaign`) own their invariants |
| **gRPC** | Inter-service synchronous calls (e.g. Campaign → Segmentation, Campaign → Template) |
| **Actor Model (Akka.NET)** | Email Sending Service pools 50 actors for high-throughput SMTP dispatch |

```

## Services

### API Gateway
**Port 5000 (HTTP) / 5001 (HTTPS)** · YARP

Single entry point for the Angular frontend. Validates JWT Bearer tokens (issued by Keycloak) before forwarding requests. Routes all `/api/*` requests to the appropriate backend service. Aggregates OpenAPI specs from every service and exposes them through a unified [Scalar](https://scalar.com) interactive documentation UI at `/scalar/v1`.

### Contact Management API
**Port 5100 (HTTP) / 5101 (HTTPS)** · Cosmos DB + Elasticsearch + Azure Table Storage + PostgreSQL (`pgvector`) + Akka.NET

Manages the contact database with support for dynamic custom fields per tenant. Publishes `ContactCreated`, `ContactUpdated`, and `ContactDeleted` domain events. A Kafka consumer indexes contacts into Elasticsearch to enable fast full-text and field-based searches used by the Segmentation Service. Includes an AI-assisted CSV bulk import pipeline backed by Azure Table Storage staging, `pgvector` learned column mappings, shared `Microsoft.Extensions.AI` Gemini integrations, Akka.NET actors, and live SSE progress updates.

### Segmentation Service
**Port 5102 (HTTP) / 5103 (HTTPS)** · Cosmos DB + Elasticsearch · gRPC

Builds dynamic contact groups by evaluating AND/OR criteria trees against Elasticsearch (including contact fields, custom fields, and `TermsLookup` campaign/link engagement queries against `campaign-engagements`). Exposes gRPC endpoints (`ListSegmentContacts`, `GetSegment`) consumed by the Campaign Service to resolve recipients at send time.

**Supported criteria operations:** `Equals`, `NotEquals`, `Contains`, `GreaterThan`, `LessThan`, `HasOpenedCampaign`, `HasNotOpenedCampaign`, `HasClickedLink` (any link in campaign), `HasNotClickedLink` (any link in campaign), `HasClickedSpecificLink` (`CampaignId:LinkId`), `HasNotClickedSpecificLink` (`CampaignId:LinkId`), `HasFailedCampaignDelivery`

### Email Template Service
**Port 5104 (HTTP) / 5105 (HTTPS)** · SQL Server + Azure Blob Storage · gRPC

Stores email template metadata in SQL Server and the rendered HTML + BeeFree JSON design in Azure Blob Storage. Includes a pre-built template catalog and automated SVG/image thumbnail generation. Supports publish/unpublish lifecycle. Exposes a gRPC endpoint (`GetHtmlEmailTemplate`) so the sending service can retrieve the compiled HTML at send time.

### Analytics Service
**Port 5106 (HTTP) / 5107 (HTTPS)** · PostgreSQL + Redis · Event Ingestion + SSE + AI

Ingests `EmailSent`, `EmailFailed`, `EmailOpened`, and `LinkClicked` events from Kafka and aggregates them into campaign summaries and per-link analytics. PostgreSQL materialized views (`mv_campaign_summaries`, `mv_campaign_link_summaries`) are refreshed concurrently using PostgreSQL advisory lock coordination (`pg_try_advisory_lock`) and live metric updates are pushed to the Angular UI via Server-Sent Events (SSE).

Generates **Automated Campaign Executive Summaries** using the shared `Microsoft.Extensions.AI` `IChatClient` (Google Gemini with automatic `FallbackModels` failover) in `InboxHero.Shared/AI`. Summaries are triggered automatically in the background as campaigns complete, persisted in PostgreSQL, broadcast over SSE, and accessible on demand via `GET /api/analytics/campaigns/{campaignId}/executive-summary` and `POST /api/analytics/campaigns/{campaignId}/executive-summary` (authorized for `Analyst`, `CampaignManager`, and `TenantOwner` roles). When Gemini is not configured, endpoints degrade gracefully while still returning deterministic live metrics.

### Campaign Service
**Port 5108 (HTTP) / 5109 (HTTPS)** · SQL Server + Redis · gRPC client

Manages the full campaign lifecycle: **Draft → Scheduled → Starting → Running → Completed** (also supports Paused, Cancelled, Failed). Links a campaign to a segment, a template, and sender configuration. Uses Redis to cache resolved contacts and template data during execution. Calls Segmentation and Template services via gRPC.

### Email Sending Service
**Port 5110 (HTTP) / 5111 (HTTPS)** · Akka.NET + Redis + SMTP

The high-throughput sending engine capable of dispatching 100k+ emails. A `TenantCoordinatorActor` manages per-tenant state; `CampaignCoordinatorActor` coordinates execution with single-flight backpressure and native `HMGET` Redis lookups; a pool of 50 `EmailSenderActor` workers dispatch via SMTP with circuit-breaker protection and simulated sending speed controlled via Azure App Configuration. Each email has contact-specific field substitution (e.g. `{{FirstName}}`) and HMAC-signed open/click tracking URLs injected before sending.

### Engagement Projection Service
**Port 5112 (HTTP) / 5113 (HTTPS)** · Elasticsearch · Event Projection

Internal event-processing service that consumes `analytics-events` (`EmailOpened`, `LinkClicked`) and `email-events` (`EmailSentEvent`, `EmailFailedEvent`) from Kafka and projects them into Elasticsearch indexes (`campaign-engagements` including per-campaign `sentIds`, `failedIds`, `openerIds`, `clickerIds` and per-link `{campaignId:N}:{linkId:N}` `clickerIds`, plus `contact-campaign-interactions` and `contact-link-clicks`) for behavioral segmentation and engagement tracking. No user-facing API.

### Tenant Management Service
**Port 5114 (HTTP) / 5115 (HTTPS)** · SQL Server

Owns the platform user lifecycle: invitations, tenant membership records, and Keycloak user provisioning. A `TenantOwner` triggers an invitation via the API; the service creates a shadow user in Keycloak (disabled), stores a 72-hour single-use token, and activates the user when the invitation is accepted. It is the sole service that calls the Keycloak Admin API. Provides a tenant selector UI for `PlatformAdmin` users to operate across tenants.

> **Distinct from ContactManagementApi**: this service manages *platform users* (people operating InboxHero), not *marketing contacts* (email recipients).

> **Status**: Implemented in PR #38.

### Template Catalog Service
**Port 5116 (HTTP) / 5117 (HTTPS)** · PostgreSQL + Azure Blob Storage

Provides a global repository of curated, pre-built Unlayer email templates categorized by industry and marketing objective. Stores template metadata in PostgreSQL and design JSON + rendered thumbnails in Azure Blob Storage. Includes an Aspire dashboard custom command (`Populate Template Catalog`) to seed starter templates into the environment on demand.

### Azure Functions

| Function | Trigger | Purpose |
|---|---|---|
| `PublishContactsEvents` | Cosmos DB Change Feed | Relays Contact outbox events to Kafka `contact-events` |
| `PublishSegmentEvents` | Cosmos DB Change Feed | Relays Segment outbox events to Kafka `segment-events` |
| `SyncTenantContactsToElasticSearch` | Cosmos DB Change Feed | Syncs contact documents to Elasticsearch on creation/update |
| `TriggerScheduledCampaigns` | Timer (every 1 min) | Finds campaigns due to start and publishes `CampaignStartingDomainEvent` to Kafka |

---

## Technology Stack

### Backend

| Layer | Technology |
|---|---|
| Runtime | .NET 11 (Preview) / ASP.NET Core (Minimal APIs) |
| Orchestration | .NET Aspire 17.0 |
| Architecture | DDD · CQRS · Vertical Slice · Outbox Pattern |
| AI Integration | `Microsoft.Extensions.AI` (`IChatClient` / `IEmbeddingGenerator`, Google Gemini) |
| Messaging | Apache Kafka (Confluent.Kafka) |
| Actor System | Akka.NET |
| CQRS Bus | MediatR |
| ORM | Entity Framework Core 10 / 11 |
| Inter-service RPC | gRPC (Grpc.AspNetCore) |
| Reverse Proxy | YARP |
| Serverless | Azure Functions (Azure.Functions.Sdk) |

### Databases & Storage

| Store | Used By |
|---|---|
| Azure Cosmos DB (NoSQL) | Contact Management, Segmentation |
| SQL Server | Campaign Service, Email Template Service, Tenant Management Service |
| PostgreSQL (`pgvector`) | Analytics Service (materialized views & executive summaries), Template Catalog Service, Contact Management API (learned CSV column embeddings) |
| Azure Blob Storage | Email Template HTML + JSON, template thumbnails, images |
| Azure Table Storage | Contact Management API (CSV import row staging) |
| Redis | Campaign execution cache, rate limiting, analytics live metrics |
| Elasticsearch | Contact search index, segment filtering |
| Azure App Configuration | Email Sending Service (dynamic delivery simulation & throttling) |

### Frontend

| Technology | Version |
|---|---|
| Angular | 21.x |
| Angular Material | 21.x |
| TypeScript | 5.9 |
| RxJS | 7.8 |
| Email Editor | angular-email-editor (Unlayer) |

### Identity & Security

| Technology | Purpose |
|---|---|
| Keycloak 26 | OIDC Identity Provider — JWT issuance, user management, group-based tenancy |
| `Keycloak.AuthServices` | .NET JWT Bearer validation + Keycloak-specific claims mapping *(added in PR #36)* |
| `angular-auth-oidc-client` | Angular OIDC client — login, token refresh, silent renew *(added in PR #41)* |

### RBAC

| Role | Scope | Permissions |
|---|---|---|
| `PlatformAdmin` | Global (realm) | System-wide admin, all tenants |
| `TenantOwner` | Tenant | Full tenant control, invite users, campaigns, analytics |
| `CampaignManager` | Tenant | Create, schedule, pause, cancel campaigns |
| `TemplateDesigner` | Tenant | Create, edit, publish templates |
| `ContactManager` | Tenant | Import and manage contact lists |
| `Analyst` | Tenant | View analytics dashboards |

> **Note**: See `docs/auth-architecture.md` and `keycloak/README.md` for the complete role definitions.



- **OpenTelemetry** — distributed tracing, metrics, structured logs across all services
- **Application Insights** — cloud monitoring sink
- **Kibana** — Elasticsearch index explorer (dev, port 5601)
- **Kafka UI** — topic browser (dev, port 8080)
- **RedisInsight** — cache browser (dev, port 5540)
- **Mailpit** — SMTP sink + email preview (dev, port 8025)

---

## Project Structure

```
InboxHero/
├── src/
│   ├── Aspire/
│   │   ├── InboxHero.AppHost          # Orchestration: wires all services, infra, and tooling
│   │   ├── InboxHero.ServiceDefaults  # OpenTelemetry, health checks, service discovery
│   │   └── InboxHero.Shared.Aspire    # Shared Aspire extension methods
│   ├── Services/
│   │   ├── InboxHero.ApiGateway                    # YARP reverse proxy + JWT validation + OpenAPI aggregation
│   │   ├── InboxHero.ContactManagementApi          # Contact CRUD + Elasticsearch indexing
│   │   ├── InboxHero.SegmentationService           # Criteria-based dynamic segments
│   │   ├── InboxHero.EmailTemplateService          # Template editor backend + Blob storage
│   │   ├── InboxHero.CampaignService               # Campaign lifecycle management
│   │   ├── InboxHero.EmailSendingService           # Akka.NET high-throughput SMTP sender
│   │   ├── InboxHero.AnalyticsService              # Event aggregation, SSE live metrics & AI executive summaries
│   │   ├── InboxHero.TenantManagementService       # Platform users, invitations, tenant memberships
│   │   ├── InboxHero.TemplateCatalogService        # Global curated email template catalog & starter templates
│   │   ├── InboxHero.AzureFunctions                # Contact & segment outbox relays
│   │   └── InboxHero.CampaignService.AzureFunctions # Campaign scheduler
│   ├── Shared/
│   │   ├── InboxHero.Shared          # Kafka, Elasticsearch, Outbox, tenant middleware, auth primitives, shared AI (Microsoft.Extensions.AI / Gemini)
│   │   ├── InboxHero.Shared.Contracts # All domain events and inter-service DTOs
│   │   └── InboxHero.Shared.Kernel   # DDD base classes (AggregateRoot, DomainEvent, etc.)
│   └── Web/
│       └── InboxHero.Web             # Angular 21 SPA
├── InboxHero.sln
└── global.json
```

---

## Getting Started

### Prerequisites

| Tool | Version |
|---|---|
| [.NET SDK](https://dotnet.microsoft.com/download) | 11.0 Preview (or 10.0+) |
| [Node.js](https://nodejs.org) | 22 LTS |
| [Docker Desktop](https://www.docker.com/products/docker-desktop/) | latest |
| [Azure Functions Core Tools](https://learn.microsoft.com/en-us/azure/azure-functions/functions-run-local) | v4 |

> All infrastructure (Kafka, Cosmos DB emulator, SQL Server, PostgreSQL, Elasticsearch, Redis, Azurite, Mailpit) is started automatically by .NET Aspire via Docker containers.

### Install Aspire Tooling

```bash
# Install the global Aspire CLI (recommended)
dotnet tool install -g Aspire.Cli

# Or install the Aspire SDK workload
dotnet workload install aspire
```

### Restore dependencies

```bash
dotnet restore InboxHero.sln
cd src/Web/InboxHero.Web && npm install
```

---

## Running the App

Start the full stack with a single command from the AppHost:

```bash
# Using the Aspire CLI
aspire run --project src/Aspire/InboxHero.AppHost

# Or using .NET CLI
dotnet run --project src/Aspire/InboxHero.AppHost
```

The Aspire dashboard opens automatically and shows all services, logs, and traces. Once everything is healthy:

| URL | Description |
|---|---|
| `http://localhost:4200` | Angular Web UI |
| `http://localhost:5000/scalar/v1` | Interactive API docs (Scalar) |
| `http://localhost:18080` | Keycloak Admin Console |
| `http://localhost:8025` | Mailpit — view sent emails in dev |
| `http://localhost:8080` | Kafka UI |
| `http://localhost:8082` | PgWeb — PostgreSQL database explorer |
| `http://localhost:5601` | Kibana (Elasticsearch) |
| `http://localhost:5540` | RedisInsight |

### Optional AI Configuration (Google Gemini)

AI-powered features — **Automated Campaign Executive Summaries** (`AnalyticsService`) and **AI-Assisted CSV Column Mapping** (`ContactManagementApi`) — share the `Microsoft.Extensions.AI` Gemini integration in `InboxHero.Shared/AI`.

- Configure the Aspire secret parameter `gemini-api-key` (injected as `Gemini__ApiKey`) via .NET user secrets on `InboxHero.AppHost` or when prompted in the Aspire dashboard.
- Optionally override the model via `Gemini:Model` (defaults to `gemini-3.8-flash`).
- If no API key is configured, both services degrade gracefully (returning deterministic metrics and fallback column mappings) without affecting core workflows.

---

## Running Tests

Run the full suite of unit, integration, and architecture tests (330+ tests across 9 test projects) using the .NET CLI:

```bash
dotnet test InboxHero.sln
```

To run a specific test suite (e.g. shared domain tests):

```bash
dotnet test tests/Shared/InboxHero.Shared.Tests/InboxHero.Shared.Tests.csproj
```

---

## First-Time Setup (Users & Tenants)

Before you can log in, you need at least one `PlatformAdmin` user and one tenant. Keycloak is the identity source — everything else is bootstrapped via the InboxHero APIs.

### Step 1 — Configure Keycloak realm

> Keycloak starts with a fresh `inboxhero` realm (auto-imported from `keycloak/realm-export.json` on first run — file is added in PR #37). The realm is pre-configured with the `memberships` protocol mapper and all required client scopes. See `keycloak/README.md` for full realm configuration details.

1. Open the Keycloak Admin Console at `http://localhost:18080`.
2. Log in with the default admin credentials (set via Aspire secrets / environment):
   - **Username:** `admin`  
   - **Password:** `admin` *(change in production)*
3. Select the **inboxhero** realm from the dropdown.

### Step 2 — Create the first PlatformAdmin user

`PlatformAdmin` is a **realm role** — assign it directly in Keycloak:

1. Go to **Users → Add user**.
2. Fill in username / email, set **Email Verified = On**, then **Save**.
3. On the **Credentials** tab, set a temporary password and uncheck "Temporary".
4. On the **Role Mappings** tab → **Realm Roles**, assign **`PlatformAdmin`**.

The user can now log in and has global admin access to all tenants.

### Step 3 — Create the first tenant group

Each tenant is a **Keycloak Group** whose name is the tenant GUID:

1. Go to **Groups → Create group**.
2. Use a UUID as the group name (e.g. `550e8400-e29b-41d4-a716-446655440000`). This is the `tenantId` used in all API calls.
3. Save the group.

### Step 4 — Invite the first TenantOwner

With the platform running, call the `TenantManagementService` invitation API (or use Scalar at `/scalar/v1`):

```http
POST /api/tenant-management/tenants/{tenantId}/invitations
Authorization: Bearer {platformAdminJwt}
Content-Type: application/json

{
  "inviteeEmail": "owner@example.com",
  "roles": ["TenantOwner"]
}
```

This creates a shadow user in Keycloak and returns an invitation token. Share the acceptance link with the invitee:

```
http://localhost:4200/auth/accept-invitation?token={invitationToken}
```

### Step 5 — Accept the invitation

The invitee opens the link, logs in (or registers) via Keycloak, and is redirected to the acceptance endpoint. The service:

1. Validates the token (not expired, not consumed).
2. Enables the Keycloak user.
3. Adds them to the tenant group.
4. Assigns the requested roles within that group.
5. Marks the token as consumed.

The user can now log in to InboxHero and will see their tenant in the tenant selector.

### Inviting additional team members

Once a `TenantOwner` is provisioned, they can invite other roles the same way — the API requires the `TenantOwner` role for the tenant:

| Role | Capabilities |
|---|---|
| `TenantOwner` | Full tenant control, invite/remove users, campaigns, analytics |
| `CampaignManager` | Create, schedule, and manage campaigns |
| `TemplateDesigner` | Create and publish email templates |
| `ContactManager` | Import and manage contact lists |
| `Analyst` | View analytics dashboards (read-only) |

---

## Kafka Topics

Each domain has a primary topic and a dead-letter queue (DLQ):

| Topic | Producer | Consumers |
|---|---|---|
| `contact-events` | Azure Functions (Cosmos trigger) | Segmentation, Contact (ES indexer) |
| `contact-events-dlq` | Kafka (auto) | — |
| `segment-events` | Azure Functions (Cosmos trigger) | — |
| `segment-events-dlq` | Kafka (auto) | — |
| `template-events` | Email Template Service | Campaign Service |
| `template-events-dlq` | Kafka (auto) | — |
| `campaign-events` | Campaign Azure Functions | Campaign Service, Email Sending |
| `campaign-events-dlq` | Kafka (auto) | — |
| `email-events` | Email Sending Service | Campaign Service, Analytics |
| `email-events-dlq` | Kafka (auto) | — |
| `analytics-events` | Analytics Service | — |
| `analytics-events-dlq` | Kafka (auto) | — |

---

## API Gateway & Documentation

All client traffic flows through the YARP API Gateway on port **5000**. Routes:

| Prefix | Backend Service |
|---|---|
| `/api/contacts` | Contact Management API |
| `/api/segments` | Segmentation Service |
| `/api/templates`, `/api/images` | Email Template Service |
| `/api/catalog` | Template Catalog Service |
| `/api/campaigns` | Campaign Service |
| `/api/analytics` | Analytics Service |
| `/api/tenant-management` | Tenant Management Service |

The gateway aggregates OpenAPI specs from every service. Visit `/scalar/v1` for an interactive playground with full request/response schemas.

---

## Roadmap

### Planned Features

- [x] **Authentication & RBAC** — Keycloak 26 OIDC with tenant-scoped roles, user invitations, and tenant switcher (PRs #36-#56)
- [x] **Contact Custom Fields** — Dynamic tenant-scoped metadata definitions and contact values (PR #60)
- [x] **Template Catalog & Thumbnails** — Pre-built email templates and automated SVG/image thumbnail generation (PRs #58, #59, #61)
- [x] **High-Throughput Campaign Engine & Simulation** — 100k+ streaming, Redis multi-key optimizations, backpressure guards, and Azure App Configuration simulation rate controls (PR #62)
- [x] **.NET 11 & Aspire 17.0 Modernization** — Solution upgraded to .NET 11 preview, `Azure.Functions.Sdk`, and .NET Aspire 17.0 (PR #75)
- [x] **Real-Time Analytics Refresh** — Server-Sent Events (SSE) live dashboard metrics and PostgreSQL advisory-lock materialized view refresh (PR #68)
- [x] **AI-Assisted CSV Contact Import** — Bulk CSV import with Azure Table Storage staging, PostgreSQL `pgvector` learned column mappings, Akka.NET actors, and SSE progress (PRs #73, #74)
- [x] **Automated Campaign Executive Summaries** — `Microsoft.Extensions.AI` (`IChatClient` + Google Gemini) campaign insights, recommendations, SSE live updates, and Angular AI Executive Summary card (Issue #70)
- [x] **Engagement-Driven Segmentation** — Create dynamic segments from finished campaigns (`HasOpenedCampaign`, `HasNotOpenedCampaign`, `HasClickedLink` any/specific URL, `HasNotClickedLink`, `HasFailedCampaignDelivery`) directly from Campaign Analytics or the Segment Builder (Issue #69)
- [ ] **Campaign A/B Testing** — Split audience between template variants and compare results
- [ ] **Webhooks** — Notify external systems on campaign completion, bounces, or unsubscribes
- [x] **Data Export** — CSV bulk export for contacts
- [ ] **Subscription Preferences Center** — Self-service unsubscribe and topic preferences
- [ ] **Campaign Approval Workflow** — Require a second reviewer before a campaign can be scheduled
- [ ] **API Key Management** — Issue and revoke per-tenant API keys for programmatic access
- [ ] **GDPR / CCPA Compliance** — Right-to-erasure, consent tracking, and data-export flows
- [ ] **Predictive Send-Time Optimization** — ML model to recommend the best send time per contact
- [ ] **AI-Powered Segmentation** — Natural language criteria builder backed by an LLM
- [x] **Template Marketplace** — Shared library of community-contributed email templates
- [ ] **Cost Reporting** — Per-tenant send volume and estimated cost dashboards
- [ ] **Plugin System** — Extensible segmentation criteria via a plug-in interface
