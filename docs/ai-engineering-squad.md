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
| Analytics & Tracking Agent | `.github/agents/analytics-agent.md` | Combined tracking + analytics: HMAC open/click endpoints, PostgreSQL materialized views, Kafka consumers |
| Elasticsearch Agent | `.github/agents/elasticsearch-agent.md` | Index design, segmentation queries, behavioral data, cross-index patterns |
| Data Engineering Agent | `.github/agents/data-engineering-agent.md` | Schema design, migrations, Outbox, PostgreSQL, Cosmos DB |
| Security Agent | `.github/agents/security-agent.md` | Input validation, HMAC, HTML injection, GDPR |
| DevOps Agent | `.github/agents/devops-agent.md` | AppHost, Docker, GitHub Actions, CI/CD |
| Performance Optimization Agent | `.github/agents/performance-optimization-agent.md` | Query tuning, Kafka throughput, Redis, Angular |
| Testing Agent | `.github/agents/testing-agent.md` | Unit tests, Aspire integration tests, Angular tests |
| Akka.NET Specialist | `.github/agents/akka-net-specialist.md` | Actor lifecycle, supervision strategies, message passing, clustering, Akka.NET debugging (community agent) |
| .NET Concurrency Specialist | `.github/agents/dotnet-concurrency-specialist.md` | Race conditions, async/await anti-patterns, thread safety, BackgroundService coordination (community agent) |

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

- **Focus**: `InboxHero.EmailSendingService` (planned) — Akka.NET actors, SMTP, Fluid template rendering, open pixel injection. Link extraction happens in CampaignService via `HtmlLinkExtractor`.
- **Key rule**: Use `Fluid.Core` NuGet for template rendering — parse template once per campaign (`IFluidTemplate`), render per contact. Template in Redis already has `{{link_N}}` placeholders. Fluid auto-encodes HTML — never disable it.

### Analytics & Tracking Agent

- **Focus**: `InboxHero.AnalyticsService` — combined tracking + analytics. PostgreSQL with materialized views, HMAC-signed tracking endpoints, Kafka consumers.
- **Key rule**: Tracking endpoints write to Outbox (never directly to Kafka). Idempotent ingestion via `ON CONFLICT DO NOTHING`. Materialized views refresh every 30s.

### Elasticsearch Agent

- **Focus**: Index design, `IEventIndex` definitions, segmentation query strategies (`ICriteriaQueryStrategy`), contact search, planned behavioral data indexing.
- **Key rule**: Always scope queries by `tenantId`. New query types must implement `ICriteriaQueryStrategy`. Index names in `ResourceNames.ElasticsearchIndex`.

### Data Engineering Agent

- **Focus**: EF Core schema, Cosmos DB containers, SQL/PostgreSQL migrations, Outbox Pattern, materialized views.
- **Key rule**: SQL/PostgreSQL = `MigrateAsync()`. Cosmos = `EnsureCreatedAsync()`. Never mix them. Always partition Cosmos by `tenantId`.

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

### Akka.NET Specialist (Community Agent)

- **Focus**: General-purpose Akka.NET expertise — actor lifecycle, supervision strategies, mailbox processing, clustering, persistence, streams, TestKit.
- **Key rule**: Use alongside the Email Sending Agent. The Email Sending Agent knows InboxHero's domain; the Akka.NET Specialist knows Akka.NET internals. Use the specialist for supervision strategy design, actor anti-pattern review, and debugging actor lifecycle issues.
- **Source**: Community agent from Petabridge (Akka.NET creators).

### .NET Concurrency Specialist (Community Agent)

- **Focus**: Race condition diagnosis, async/await patterns, thread safety, synchronization primitives, flaky test debugging.
- **Key rule**: Use when debugging non-deterministic failures, reviewing concurrent BackgroundService code (`SqlOutboxProcessor`, `NpgsqlOutboxProcessor`, `KafkaEventsHandler`, `MaterializedViewRefreshService`), or auditing shared state like `IdempotencyStore`. Advisory role — invoked for specific concurrency concerns, not routine feature work.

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

Step 5: Email Sending Agent + Akka.NET Specialist
  → Email Sending Agent: design actor hierarchy for InboxHero domain
  → Akka.NET Specialist: review supervision strategy, mailbox config, failure handling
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
┌─────────────────┐ ┌───────────────┐ ┌────────────────────┐
│    Backend      │ │  Email Sending│ │  Analytics &       │
│  Engineering   │ │     Agent     │ │  Tracking Agent    │
│     Agent      │ └───────┬───────┘ └────────────────────┘
└────────┬────────┘         │
         │          ┌───────┴───────┐
         │          │  Akka.NET     │
         │          │  Specialist   │
         │          │  (advises)    │
         │          └───────────────┘
         │
         ▼
┌─────────────────┐ ┌───────────────┐ ┌────────────────┐
│     Data        │ │  Performance  │ │ Elasticsearch  │
│  Engineering   │ │ Optimization  │ │    Agent       │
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

The **Akka.NET Specialist** is a focused advisor that works alongside the **Email Sending Agent** — providing deep Akka.NET expertise (supervision, mailboxes, clustering) while the Email Sending Agent provides InboxHero domain context.

The **Elasticsearch Agent** works alongside both the **Backend Engineering Agent** (for segmentation queries) and the **Data Engineering Agent** (for index design).

The **Security Agent** and **DevOps Agent** are cross-cutting — they review and contribute to every feature regardless of which domain agent leads implementation.

The **Testing Agent** is invoked last in the development cycle but should write test plans early.

---

## 8. Prompt Templates (`.github/prompts/`)

GitHub Copilot agents **cannot call each other** — there's no orchestrator agent that delegates to sub-agents. You are the orchestrator.

To make this practical, use **prompt template files** in `.github/prompts/`. Each file is a step-by-step checklist with the exact prompt to paste into Copilot Chat for each agent, in the correct order.

| Prompt Template | Purpose |
|---|---|
| `build-email-sending-service.prompt.md` | 18-step orchestration: architecture → infrastructure → actors → SMTP → security → tests → cluster scaling |

### How to use a prompt template

1. Open the `.prompt.md` file
2. Copy each step's prompt into Copilot Chat with the specified `@agent-name`
3. Check off each step as you complete it
4. Move to the next step — each builds on the previous

### Creating new prompt templates

When planning a new major feature, create a `.github/prompts/<feature>.prompt.md` that:
1. Lists the agents in order (Architecture → DevOps → Domain → Security → Performance → Testing)
2. Includes the exact prompt for each agent
3. Has checkboxes for tracking progress
4. Ends with a validation section
