# Routing Rules — InboxHero

## Work Type → Agent

| Work Type | Agent | Examples |
|-----------|-------|---------|
| Architecture & review | Architect 🏗️ | Service boundaries, event flows, DDD aggregates, technology decisions, Aspire wiring |
| Backend features | Backend 🔧 | MediatR handlers, Minimal API endpoints, EF Core, Cosmos DB, Vertical Slice features |
| Frontend features | Frontend ⚛️ | Angular 21 components, signals, Angular Material, routing, HTTP interceptors |
| Analytics & tracking | Analytics 📊 | PostgreSQL materialized views, HMAC tracking pixels, Kafka event ingestion, dashboards |
| Security review | Security 🔒 | API endpoint auth, HMAC token validation, secrets management, GDPR, HTML injection |
| Tests & quality | Testing 🧪 | xUnit tests, NSubstitute mocks, Aspire integration tests, Angular component tests |
| Data layer | Data 💾 | Schema design, EF Core migrations, indexing, Cosmos DB partitioning, Outbox table setup |
| Infrastructure & CI/CD | DevOps ⚙️ | Aspire AppHost, Docker containers, GitHub Actions, environment config, Kafka topics |
| Elasticsearch | Search 🔍 | Index mappings, segmentation queries, contact search, behavioral data indexing |
| Email pipeline | EmailSending ✉️ | Akka.NET actors, SMTP adapters, Fluid template rendering, rate limiting, Redis cache |
| Performance tuning | Performance ⚡ | PostgreSQL query tuning, EF Core optimization, Redis caching, Angular bundle size |
| Akka.NET specifics | AkkaNet 🎭 | Actor lifecycle, message passing, cluster coordination, persistence, stream processing |
| Concurrency issues | Concurrency 🔀 | Thread safety, async/await patterns, race conditions, synchronization primitives |
| Domain modeling | Domain 🏛️ | Aggregate roots, value objects, domain events, invariants, DDD entity design |

## Service Ownership

| Service / Area | Primary | Secondary |
|----------------|---------|-----------|
| `src/Services/InboxHero.ContactManagementApi/` | Backend 🔧 | Data 💾 |
| `src/Services/InboxHero.SegmentationService/` | Search 🔍 | Backend 🔧 |
| `src/Services/InboxHero.EmailTemplateService/` | Backend 🔧 | Data 💾 |
| `src/Services/InboxHero.CampaignService/` | Backend 🔧 | Architect 🏗️ |
| `src/Services/InboxHero.AnalyticsService/` | Analytics 📊 | Data 💾 |
| `src/Services/InboxHero.EmailSendingService/` | EmailSending ✉️ | AkkaNet 🎭 |
| `src/Services/InboxHero.ApiGateway/` | DevOps ⚙️ | Backend 🔧 |
| `src/Aspire/InboxHero.AppHost/` | DevOps ⚙️ | Architect 🏗️ |
| `src/Shared/InboxHero.Shared/` | Architect 🏗️ | Backend 🔧 |
| `src/Shared/InboxHero.Shared.Contracts/` | Architect 🏗️ | Backend 🔧 |
| `src/Shared/InboxHero.Shared.Kernel/` | Architect 🏗️ | Data 💾 |
| `*/Domain/` | Domain 🏛️ | Architect 🏗️ |
| `src/Web/InboxHero.Web/` | Frontend ⚛️ | — |
| `tests/` | Testing 🧪 | — |

## Routing Principles

1. **Eager by default** — spawn agents who could usefully start work, including anticipatory downstream work.
2. **Scribe always runs** after substantial work, always as `mode: "background"`. Never blocks.
3. **Quick facts → coordinator answers directly.** Don't spawn for trivial questions.
4. **Two agents could handle it** → pick the one whose domain is the primary concern.
5. **"Team, ..." → fan-out.** Spawn all relevant agents in parallel as `mode: "background"`.
6. **Anticipate downstream.** Feature being built? Spawn Testing for test cases from requirements simultaneously.
7. **Architecture-impact check → Architect.** Any change touching service boundaries, event flows, or new Kafka topics should involve Architect.
8. **Cross-cutting concerns** → route to Architect first, then fan out to affected service owners.
