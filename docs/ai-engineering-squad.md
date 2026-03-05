# InboxHero — AI Engineering Squad

This document describes the AI Engineering Squad for InboxHero: a set of specialised GitHub Copilot agents aligned with the architecture, patterns, and technology choices of this repository. Each agent can be invoked from GitHub Copilot Chat using the `@agent-name` syntax.

---

## 1. Repository Architecture Summary

InboxHero is a distributed, event-driven **Email Marketing Platform** built on **.NET 10 + .NET Aspire** and Azure.

### Core Design Pillars

| Pillar | Implementation |
|---|---|
| Domain-Driven Design (DDD) | Aggregates (`AuditableEntity`, `IAggregateRoot`), domain events, value objects |
| CQRS | MediatR v14; Commands mutate + raise events; Queries read from DbContext/Elasticsearch |
| Vertical Slice Architecture | `Features/<Entity>/<Operation>/` folders; no layer folders |
| Outbox Pattern | `PublishDomainEventInterceptor` → `OutboxMessage`; relay via Azure Functions or `SqlOutboxProcessor` |
| Event-Driven | Kafka topics for async cross-service communication |
| gRPC | Synchronous cross-service queries (SegmentationService ↔ CampaignService) |
| Polyglot Persistence | Cosmos DB, SQL Server, Elasticsearch, Azure Blob Storage, Redis (planned) |

### Service Map

```
┌─────────────────────────────────────────────────────────┐
│                    Angular SPA (port 4200)               │
└──────────────────────────┬──────────────────────────────┘
                           │ HTTP /api/*
┌──────────────────────────▼──────────────────────────────┐
│              YARP API Gateway (port 5000)                │
│         /api/contacts  /api/segments                     │
│         /api/templates /api/campaigns /api/analytics     │
└──┬───────────┬──────────┬──────────┬──────────┬─────────┘
   │           │          │          │          │
   ▼           ▼          ▼          ▼          ▼
Contacts  Segmentation Templates  Campaigns  Analytics ◄─────────────────────────┐
Cosmos+ES  Cosmos+ES   SQL+Blob   SQL+Redis  Elasticsearch                       │
   │           ▲          │          │                                            │
   └──contact-events──────┘          │ campaigns-events                          │
              Kafka                  │                                            │
                                     ▼                                            │
                              EmailSending ──── email-sent-events ──────────────►│
                               Akka.NET                                           │
                                     │                                            │
                                     └──── email-sent-events ──►Tracking          │
                                                                Cosmos+ES         │
                                                                    │             │
                                                         tracking-events ────────►│
                                                                                  │
                                                         campaigns-events ───────►│
```

### Implementation Status

| Service | Status |
|---|---|
| ContactManagementApi | ✅ Complete |
| SegmentationService | ✅ Complete |
| EmailTemplateService | ⚠️ Partial (no Kafka outbox relay) |
| CampaignService | ⚠️ Partial (no SQL outbox relay, Redis gap) |
| CampaignService.AzureFunctions | ⚠️ Partial (no idempotency, no Redis freeze) |
| EmailSendingService | ❌ Not yet implemented |
| TrackingService | ❌ Not yet implemented |
| AnalyticsService | ❌ Not yet implemented |

---

## 2. Detected Technologies

### Backend

| Technology | Usage |
|---|---|
| .NET 10 | All microservices |
| .NET Aspire | Orchestration, service discovery, container management |
| ASP.NET Core Minimal API | REST endpoints (no controllers) |
| MediatR v14 | CQRS dispatch |
| EF Core 10 | ORM for Cosmos DB and SQL Server |
| gRPC (Grpc.AspNetCore) | SegmentationService ↔ CampaignService |
| Akka.NET | Planned — EmailSendingService actor model |
| Azure Functions | Outbox relay (Cosmos trigger) + Campaign scheduling timer |
| YARP | API Gateway reverse proxy |

### Storage & Infrastructure

| Technology | Usage |
|---|---|
| Azure Cosmos DB | ContactManagementApi, SegmentationService (+ planned TrackingService, EmailSendingService) |
| SQL Server | CampaignService, EmailTemplateService |
| Elasticsearch | Contact search, segmentation criteria, analytics |
| Azure Blob Storage | Email template HTML + BeeFree JSON |
| Redis | Planned — campaign execution snapshots, rate limiting |
| Kafka | Event bus (contact-events, segment-events, template-events, campaigns-events) |

### Frontend

| Technology | Usage |
|---|---|
| Angular 19 | SPA — standalone components, OnPush change detection |
| Angular Material + CDK | UI component library |
| RxJS 7.8 | Reactive state management |
| TypeScript 5.6 | Type safety |

---

## 3. Recommended AI Agents

| Agent | File | Primary Domain |
|---|---|---|
| Architecture Agent | `.github/agents/architecture-agent.md` | Service boundaries, event flows, Aspire wiring |
| Backend Engineering Agent | `.github/agents/backend-engineering-agent.md` | Feature slices, CQRS, EF Core, JSON |
| Email Sending Agent | `.github/agents/email-sending-agent.md` | Akka.NET, SMTP, template rendering |
| Link Tracking Agent | `.github/agents/link-tracking-agent.md` | HMAC tokens, pixel tracking, click redirects |
| Analytics Agent | `.github/agents/analytics-agent.md` | Kafka aggregation, Elasticsearch metrics, dashboards |
| Data Engineering Agent | `.github/agents/data-engineering-agent.md` | Schema design, migrations, Outbox, Elasticsearch |
| Security Agent | `.github/agents/security-agent.md` | Input validation, HMAC, HTML injection, GDPR |
| DevOps Agent | `.github/agents/devops-agent.md` | AppHost, Docker, GitHub Actions, CI/CD |
| Performance Optimization Agent | `.github/agents/performance-optimization-agent.md` | Query tuning, Kafka throughput, Redis, Angular |
| Testing Agent | `.github/agents/testing-agent.md` | Unit tests, Aspire integration tests, Angular tests |

---

## 4. Detailed Agent Configuration

See individual agent files in `.github/agents/` for full configuration. Below is a quick-reference summary.

### Architecture Agent

- **Focus**: Service topology, Kafka event flows, gRPC contracts, Aspire AppHost wiring.
- **Key rule**: Every new service must be registered in AppHost with all `.WithReference(...)` dependencies. All resource names via `ResourceNames.cs`.

### Backend Engineering Agent

- **Focus**: Feature slices inside existing .NET services.
- **Key rule**: `Features/<Entity>/<Op>/` layout only; register types in JSON source-gen context; never bypass MediatR.

### Email Sending Agent

- **Focus**: `InboxHero.EmailSendingService` (planned) — Akka.NET actors, SMTP, template rendering, field substitution.
- **Key rule**: HTML-encode all merge tags. SMTP is async (actor-based). History in Cosmos DB (metadata only).

### Link Tracking Agent

- **Focus**: `InboxHero.TrackingService` (planned) — open pixel, click redirect, HMAC tokens, Cosmos + Elasticsearch.
- **Key rule**: Validate redirect URLs against allowlist. Hash IPs before storage. Token expiry mandatory.

### Analytics Agent

- **Focus**: `InboxHero.AnalyticsService` (planned) — Kafka consumer, Elasticsearch aggregations, dashboard API.
- **Key rule**: Expose only aggregated stats. Use atomic Elasticsearch `update_by_script` for counters. Idempotent consumers.

### Data Engineering Agent

- **Focus**: EF Core schema, Cosmos DB containers, SQL migrations, Elasticsearch mappings, Outbox Pattern.
- **Key rule**: SQL = `MigrateAsync()`. Cosmos = `EnsureCreatedAsync()`. Never mix them. Always partition Cosmos by `tenantId`.

### Security Agent

- **Focus**: Endpoint hardening, secrets, HTML injection, open redirect, GDPR.
- **Key rule**: HTML-encode all user data before email rendering. CORS only at gateway. No secrets in code.

### DevOps Agent

- **Focus**: AppHost, Dockerfiles, GitHub Actions, environment configuration.
- **Key rule**: `global.json` pins SDK — do not change without consensus. Always add topics to AppHost via `EnsureTopicExists`.

### Performance Optimization Agent

- **Focus**: Elasticsearch query tuning, EF Core `AsNoTracking()`, Kafka consumer batching, Redis caching, Angular `OnPush`.
- **Key rule**: Filter context in ES, `AsNoTracking()` in queries, bounded mailboxes in Akka.NET.

### Testing Agent

- **Focus**: xUnit + NSubstitute unit tests, Aspire integration test fixtures, Angular Jasmine tests.
- **Key rule**: Integration tests use Aspire test fixtures with real containers. Unit tests use NSubstitute mocks. Never modify existing tests.

---

## 5. Example Prompts per Agent

### Architecture Agent

```
@architecture-agent A new "Subscription Preferences" service needs to be added. What service boundaries, storage, and Kafka topics should it use?
```

```
@architecture-agent Map the complete event flow for launching an email campaign from scheduling through delivery and tracking.
```

### Backend Engineering Agent

```
@backend-engineering-agent Add a Pause/Resume endpoint for a running campaign. Implement the domain method, command handler, and endpoint.
```

```
@backend-engineering-agent Add bulk contact import (CSV) to ContactManagementApi — design the command, validation, and Kafka event flow.
```

### Email Sending Agent

```
@email-sending-agent Implement the CampaignSenderActor that fetches contacts via gRPC, throttles with Redis, and dispatches to the EmailWorkerActor pool.
```

```
@email-sending-agent Implement field substitution with HTML-safe escaping for merge tags {{FirstName}}, {{LastName}}, {{UnsubscribeUrl}}.
```

### Link Tracking Agent

```
@link-tracking-agent Implement the HMAC token generation service for open and click tracking URLs.
```

```
@link-tracking-agent Create the GET /track/click/{token} endpoint with redirect URL allowlist validation.
```

### Analytics Agent

```
@analytics-agent Design the Elasticsearch mapping for campaign-stats including painless scripts for atomic counter increments.
```

```
@analytics-agent Add an Angular dashboard page showing open rate and click rate charts using Angular Material.
```

### Data Engineering Agent

```
@data-engineering-agent Close the CampaignService outbox relay gap — add a SqlOutboxProcessor that publishes to `campaigns-events`.
```

```
@data-engineering-agent The contacts Elasticsearch index needs a `tags` field. Add the mapping and update ContactSearchDocument.
```

### Security Agent

```
@security-agent Audit the click-tracking endpoint for open redirect vulnerabilities and provide a safe URL validation implementation.
```

```
@security-agent Design the GDPR right-to-erasure flow: which services are involved, what data must be deleted, and how is it coordinated?
```

### DevOps Agent

```
@devops-agent Create a GitHub Actions CI workflow: build, test, lint Angular, and build Docker images on push to main.
```

```
@devops-agent Register the EmailSendingService in AppHost with Kafka, Redis, Cosmos, and the Mailhog SMTP container.
```

### Performance Optimization Agent

```
@performance-optimization-agent The contact list is slow for 100k+ contacts. Profile the Elasticsearch query and suggest index improvements.
```

```
@performance-optimization-agent Implement Redis-based rate limiting for email campaigns with a configurable emails-per-second cap.
```

### Testing Agent

```
@testing-agent Scaffold the InboxHero.IntegrationTests project with the Aspire testing fixture and a first contact creation test.
```

```
@testing-agent Write unit tests for the Campaign aggregate status transitions.
```

---

## 6. Suggested Development Workflow Using These Agents

### 6.1 Implementing a New Feature (e.g., Email Campaign Sending)

```
Step 1: Architecture Agent
  → Design service boundaries, Kafka topics, gRPC contracts
  → Update architecture.md and ResourceNames.cs

Step 2: DevOps Agent
  → Register EmailSendingService in AppHost/Program.cs
  → Add Redis + Mailhog container references

Step 3: Data Engineering Agent
  → Design Cosmos DB email history schema
  → Add Redis caching strategy for execution snapshots

Step 4: Backend Engineering Agent
  → Implement CampaignStartingDomainEventHandler (transition to Running)
  → Implement SQL Outbox relay for campaigns-events

Step 5: Email Sending Agent
  → Implement Akka.NET actor hierarchy
  → Implement SMTP adapter and template rendering

Step 6: Security Agent
  → Review HTML injection risks in template rendering
  → Ensure no secrets are hardcoded

Step 7: Performance Optimization Agent
  → Size Akka.NET worker pool
  → Tune Kafka consumer batch size

Step 8: Testing Agent
  → Write unit tests for CampaignSenderActor
  → Write integration test: campaign scheduled → emails sent
```

### 6.2 Implementing Click Tracking

```
Step 1: Architecture Agent
  → Define TrackingService boundaries, tracking-events Kafka topic

Step 2: Security Agent
  → Design HMAC token structure and expiry policy
  → Define redirect URL allowlist validation strategy

Step 3: Link Tracking Agent
  → Implement open pixel and click redirect endpoints
  → Implement token generation and validation

Step 4: Data Engineering Agent
  → Design Cosmos DB tracking event schema (partitioned by campaignId)
  → Define Elasticsearch tracking-events index mapping

Step 5: DevOps Agent
  → Register TrackingService in AppHost

Step 6: Testing Agent
  → Write unit tests for HMAC validation
  → Write integration tests for open/click recording
```

### 6.3 Building an Analytics Dashboard

```
Step 1: Architecture Agent
  → Define AnalyticsService Kafka subscriptions and API contracts

Step 2: Analytics Agent
  → Implement Kafka consumers for email-sent-events and tracking-events
  → Implement Elasticsearch campaign-stats aggregation

Step 3: Data Engineering Agent
  → Design campaign-stats Elasticsearch index mapping and painless scripts

Step 4: Backend Engineering Agent (AnalyticsService API)
  → Implement GET /api/analytics/campaigns/{id} endpoint
  → Implement timeline and per-link endpoints

Step 5: DevOps Agent
  → Add analytics-route to YARP gateway configuration
  → Register AnalyticsService in AppHost

Step 6: Performance Optimization Agent
  → Review Elasticsearch aggregation query performance
  → Add filter context and caching headers

Step 7: Testing Agent
  → Write integration tests for analytics Kafka consumers
  → Write Angular service unit tests for analytics API calls
```

### 6.4 Implementing Segmentation Queries

```
Step 1: Architecture Agent
  → Review segment criteria model compatibility with new field types

Step 2: Backend Engineering Agent
  → Add new criteria field support to CriteriaQueryStrategyResolver

Step 3: Data Engineering Agent
  → Update Elasticsearch contacts index mapping for new fields

Step 4: Performance Optimization Agent
  → Review criteria query for filter context usage
  → Profile performance with large datasets

Step 5: Testing Agent
  → Add unit tests for new criteria strategy implementations
```

---

## 7. Agent Collaboration Diagram

```
                    ┌─────────────────┐
                    │  Architecture   │
                    │     Agent       │
                    │  (orchestrates) │
                    └────────┬────────┘
                             │ defines boundaries + contracts
          ┌──────────────────┼──────────────────┐
          ▼                  ▼                  ▼
┌─────────────────┐ ┌───────────────┐ ┌────────────────┐
│    Backend      │ │  Email Sending│ │  Link Tracking │
│  Engineering   │ │     Agent     │ │     Agent      │
│     Agent      │ └───────┬───────┘ └───────┬────────┘
└────────┬────────┘         │                 │
         │                  │                 │
         ▼                  ▼                 ▼
┌─────────────────┐ ┌───────────────┐ ┌────────────────┐
│     Data        │ │  Performance  │ │   Analytics    │
│  Engineering   │ │ Optimization  │ │     Agent      │
│     Agent      │ │     Agent     │ └────────────────┘
└────────┬────────┘ └───────────────┘
         │
         ▼
┌─────────────────────────────────────────────┐
│          Security Agent     DevOps Agent    │
│          (cross-cutting) (cross-cutting)    │
└─────────────────────────────────────────────┘
         │                          │
         └──────────────────────────┘
                       │
                       ▼
              ┌────────────────┐
              │ Testing Agent  │
              │ (validates all)│
              └────────────────┘
```

The **Security Agent** and **DevOps Agent** are cross-cutting — they review and contribute to every feature regardless of which domain agent leads implementation.

The **Testing Agent** is invoked last in the development cycle but should write test plans early.
