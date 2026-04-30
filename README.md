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
- [First-Time Setup (Users & Tenants)](#first-time-setup-users--tenants)
- [Kafka Topics](#kafka-topics)
- [API Gateway & Documentation](#api-gateway--documentation)
- [Roadmap](#roadmap)

---

## Features

- **Contact Management** — Create, update, delete, and search contacts. Full-text search powered by Elasticsearch.
- **Dynamic Segmentation** — Build smart contact groups with AND/OR criteria (equals, contains, greater-than, etc.) evaluated against Elasticsearch indexes.
- **Email Template Editor** — Design responsive emails with a visual WYSIWYG editor (Unlayer-compatible). Templates are versioned and stored as HTML + JSON in Azure Blob Storage.
- **Campaign Lifecycle** — Create campaigns in Draft, schedule them, monitor them through Running → Completed. Supports Pause, Resume, and Cancel.
- **High-Throughput Email Sending** — Akka.NET actor pool (50 workers) handles large campaign sends with circuit-breaker resiliency, per-contact field substitution, and HMAC-signed tracking URLs.
- **Open & Click Tracking** — Pixel-based open tracking and signed redirect URLs for link-click tracking.
- **Real-Time Analytics** — Aggregated campaign summaries (opens, clicks, sends, failures) backed by PostgreSQL materialized views.
- **Authentication & RBAC** — Keycloak OIDC with JWT validation. Uses a fine-grained, permission-based model where Keycloak is the source of truth for roles and their capabilities. Supports six tenant-scoped roles (`TenantOwner`, `CampaignManager`, etc.) and a global `PlatformAdmin`.
- **Multi-Tenancy** — Tenant ID propagated via `X-Tenant-Id` header; `TenantMiddleware` validates the header and sets up tenant context. Permission validation is enforced by `PermissionHandler` using the `IPermissionProvider` abstraction.
- **Invitation Workflow** — `TenantOwner` invites users via email; `TenantManagementService` provisions them in Keycloak with a 72-hour single-use token, and new users complete password setup through a Keycloak-hosted email flow.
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

---

## Services

### API Gateway
**Port 5000 (HTTP) / 5001 (HTTPS)** · YARP

Single entry point for the Angular frontend. Validates JWT Bearer tokens (issued by Keycloak) before forwarding requests. Routes all `/api/*` requests to the appropriate backend service. Aggregates OpenAPI specs from every service and exposes them through a unified [Scalar](https://scalar.com) interactive documentation UI at `/scalar/v1`.

### Contact Management API
**Port 5100 (HTTP) / 5101 (HTTPS)** · Cosmos DB + Elasticsearch

Manages the contact database. Publishes `ContactCreated`, `ContactUpdated`, and `ContactDeleted` domain events. A Kafka consumer indexes contacts into Elasticsearch to enable fast full-text and field-based searches used by the Segmentation Service.

### Segmentation Service
**Port 5102 (HTTP) / 5103 (HTTPS)** · Cosmos DB + Elasticsearch · gRPC

Builds dynamic contact groups by evaluating AND/OR criteria trees against Elasticsearch. Exposes gRPC endpoints (`ListSegmentContacts`, `GetSegment`) consumed by the Campaign Service to resolve recipients at send time.

**Supported criteria operations:** `Equals`, `Contains`, `StartsWith`, `EndsWith`, `GreaterThan`, `LessThan`, `IsEmpty`, `IsNotEmpty`

### Email Template Service
**Port 5104 (HTTP) / 5105 (HTTPS)** · SQL Server + Azure Blob Storage · gRPC

Stores email template metadata in SQL Server and the rendered HTML + BeeFree JSON design in Azure Blob Storage. Supports publish/unpublish lifecycle. Exposes a gRPC endpoint (`GetHtmlEmailTemplate`) so the sending service can retrieve the compiled HTML at send time.

### Analytics Service
**Port 5106 (HTTP) / 5107 (HTTPS)** · PostgreSQL + Redis · Event Ingestion

Ingests `EmailSent`, `EmailFailed`, `EmailOpened`, and `LinkClicked` events from Kafka and aggregates them into campaign summaries via the Outbox Pattern. Materialized views are periodically refreshed for fast dashboard queries. Provides endpoints for campaign-level and per-link analytics.

### Campaign Service
**Port 5108 (HTTP) / 5109 (HTTPS)** · SQL Server + Redis · gRPC client

Manages the full campaign lifecycle: **Draft → Scheduled → Starting → Running → Completed** (also supports Paused, Cancelled, Failed). Links a campaign to a segment, a template, and sender configuration. Uses Redis to cache resolved contacts and template data during execution. Calls Segmentation and Template services via gRPC.

### Email Sending Service
**Port 5110 (HTTP) / 5111 (HTTPS)** · Akka.NET + Redis + SMTP

The high-throughput sending engine. A `TenantCoordinatorActor` manages per-tenant state; `CampaignCoordinatorActor` drives per-campaign batches; a pool of 50 `EmailSenderActor` workers dispatch via SMTP with circuit-breaker protection. Each email has contact-specific field substitution (e.g. `{{FirstName}}`) and HMAC-signed open/click tracking URLs injected before sending.

### Engagement Projection Service
**Port 5112 (HTTP) / 5113 (HTTPS)** · Elasticsearch · Event Projection

Internal event-processing service that consumes Analytics events from Kafka and projects them into Elasticsearch indexes for behavioral segmentation and engagement tracking. No user-facing API.

### Tenant Management Service
**Port 5114 (HTTP) / 5115 (HTTPS)** · SQL Server

Owns the platform user lifecycle: invitations, tenant membership records, and Keycloak user provisioning. A `TenantOwner` triggers an invitation via the API; the service creates a shadow user in Keycloak (disabled), stores a 72-hour single-use token, and then either redirects existing users through Keycloak sign-in or sends new users a Keycloak-hosted password setup email before acceptance completes. It is the sole service that calls the Keycloak Admin API. Provides a tenant selector UI for `PlatformAdmin` users to operate across tenants.

> **Distinct from ContactManagementApi**: this service manages *platform users* (people operating InboxHero), not *marketing contacts* (email recipients).

> **Status**: Implemented in PR #38.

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
| Runtime | .NET 10 / ASP.NET Core (Minimal APIs) |
| Orchestration | .NET Aspire |
| Architecture | DDD · CQRS · Vertical Slice · Outbox Pattern |
| Messaging | Apache Kafka (Confluent.Kafka) |
| Actor System | Akka.NET |
| CQRS Bus | MediatR |
| ORM | Entity Framework Core 10 |
| Inter-service RPC | gRPC (Grpc.AspNetCore) |
| Reverse Proxy | YARP |
| Serverless | Azure Functions v4 |

### Databases & Storage

| Store | Used By |
|---|---|
| Azure Cosmos DB (NoSQL) | Contact Management, Segmentation |
| SQL Server | Campaign Service, Email Template Service, Tenant Management Service |
| PostgreSQL | Analytics Service |
| Azure Blob Storage | Email Template HTML + JSON, images |
| Redis | Campaign execution cache, rate limiting, analytics materialized views |
| Elasticsearch | Contact search index, segment filtering |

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
| Keycloak 26 | OIDC Identity Provider — Source of truth for roles and permissions using Composite Roles. |
| `Keycloak.AuthServices` | .NET JWT Bearer validation + Keycloak-specific claims mapping. |
| `angular-auth-oidc-client` | Angular OIDC client — login, token refresh, silent renew. |

### RBAC (Keycloak-Driven)

| Role | Scope | Permissions (Composite) |
|---|---|---|
| `PlatformAdmin` | Global (realm) | `permission:platform:admin` (Global bypass) |
| `TenantOwner` | Tenant | All `permission:*` roles for the tenant |
| `CampaignManager`| Tenant | `campaigns:manage`, `contacts:view`, `segments:view`, `templates:view` |
| `TemplateDesigner`| Tenant | `templates:manage`, `templates:view` |
| `ContactManager` | Tenant | `contacts:manage`, `segments:manage`, `contacts:view`, `segments:view` |
| `Analyst` | Tenant | `analytics:view`, `campaigns:view` |

> **Note**: Permissions are delivered as `permission:module:action` claims in the JWT. See `docs/auth-architecture.md` for details.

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
│   │   ├── InboxHero.AnalyticsService              # Event aggregation + dashboards
│   │   ├── InboxHero.TenantManagementService       # Platform users, invitations, tenant memberships
│   │   ├── InboxHero.AzureFunctions                # Contact & segment outbox relays
│   │   └── InboxHero.CampaignService.AzureFunctions # Campaign scheduler
│   ├── Shared/
│   │   ├── InboxHero.Shared          # Kafka, Elasticsearch, Outbox, tenant middleware, auth primitives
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
| [.NET SDK](https://dotnet.microsoft.com/download) | 10.0 or later |
| [Node.js](https://nodejs.org) | 22 LTS |
| [Docker Desktop](https://www.docker.com/products/docker-desktop/) | latest |
| [Azure Functions Core Tools](https://learn.microsoft.com/en-us/azure/azure-functions/functions-run-local) | v4 |

> All infrastructure (Kafka, Cosmos DB emulator, SQL Server, PostgreSQL, Elasticsearch, Redis, Azurite, Mailpit) is started automatically by .NET Aspire via Docker containers.

### Install the Aspire workload

```bash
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
| `http://localhost:5601` | Kibana (Elasticsearch) |
| `http://localhost:5540` | RedisInsight |

---

## First-Time Setup (Users & Tenants)

Before you can log in, you need at least one `PlatformAdmin` user and one tenant. Keycloak is the identity source — everything else is bootstrapped via the InboxHero APIs.

### Step 1 — Configure Keycloak realm

> Keycloak starts with a fresh `inboxhero` realm (auto-imported from `keycloak/realm-export.json` on first run — file is added in PR #37). The realm is pre-configured with the `memberships` protocol mapper, required client scopes, and a local SMTP server that points to Mailpit so Keycloak can send hosted password setup emails during development. See `keycloak/README.md` for full realm configuration details.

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

The invitee opens the link in the Angular app:

1. The app loads the invitation preview from `TenantManagementService`.
2. **Existing Keycloak users** are redirected to Keycloak sign-in and then returned to `/auth/accept-invitation`.
3. **New users** trigger Keycloak's `execute-actions-email` flow, which sends a password setup email through Mailpit in local development.
4. After Keycloak sign-in or password setup completes, the service validates the invitation, adds the user to the tenant group, updates membership attributes, and marks the invitation as consumed.

The user can now sign in to InboxHero and will see their tenant in the tenant selector.

> In local development, open `http://localhost:8025` to inspect the Keycloak-hosted password setup email sent for newly invited users.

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
| `/api/campaigns` | Campaign Service |
| `/api/analytics` | Analytics Service |
| `/api/tenant-management` | Tenant Management Service |

The gateway aggregates OpenAPI specs from every service. Visit `/scalar/v1` for an interactive playground with full request/response schemas.

---

## Roadmap

### Planned Features

- 🚧 **Authentication & RBAC** — Keycloak OIDC with tenant-scoped roles and invitation workflow *(implemented in PRs #36-#41)*
- [ ] **Campaign A/B Testing** — Split audience between template variants and compare results
- [ ] **Webhooks** — Notify external systems on campaign completion, bounces, or unsubscribes
- [ ] **Data Import / Export** — CSV bulk import and export for contacts
- [ ] **Subscription Preferences Center** — Self-service unsubscribe and topic preferences
- [ ] **Campaign Approval Workflow** — Require a second reviewer before a campaign can be scheduled
- [ ] **API Key Management** — Issue and revoke per-tenant API keys for programmatic access
- [ ] **GDPR / CCPA Compliance** — Right-to-erasure, consent tracking, and data-export flows
- [ ] **Predictive Send-Time Optimization** — ML model to recommend the best send time per contact
- [ ] **AI-Powered Segmentation** — Natural language criteria builder backed by an LLM
- [ ] **Multi-Channel Sending** — SMS and push notification adapters alongside email
- [ ] **Template Marketplace** — Shared library of community-contributed email templates
- [ ] **Real-Time Analytics Refresh** — WebSocket / SignalR push for live dashboard updates
- [ ] **Cost Reporting** — Per-tenant send volume and estimated cost dashboards
- [ ] **Plugin System** — Extensible segmentation criteria via a plug-in interface
