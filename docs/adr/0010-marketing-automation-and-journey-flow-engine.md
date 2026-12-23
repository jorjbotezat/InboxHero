# ADR 0010 — Marketing Automation & User Journey Flow Engine

- **Status**: Accepted
- **Date**: 2026-12-22
- **Related Issue**: [#72 — Phase 4: Unified Marketing Automation & User Journey Flow Engine](https://github.com/jorjbotezat/InboxHero/issues/72)
- **Related ADRs**: [ADR 0002](0002-polyglot-persistence-and-transactional-outbox-kafka.md), [ADR 0004](0004-akka-net-actor-workflows-email-dispatch-and-csv-import.md), [ADR 0009](0009-relational-database-strategy-and-template-catalog-isolation.md)

---

## Context

InboxHero supports one-off Broadcast campaigns, dynamic Elasticsearch segments, and real-time open/click analytics. To support multi-step lifecycle automation (welcome series, post-campaign follow-ups, engagement-based re-engagement, and behavioral branching), we need a durable **User Journey Flow Engine** that:

1. Evaluates triggers (`SegmentMatched`, `CampaignCompleted`, `ContactCreated`) in real time without Elasticsearch refresh-lag races.
2. Executes validated acyclic DAG workflows (`Trigger`, `SendEmail`, `Delay`, `Condition` with `If/Else` branch convergence) for 100k+ contacts.
3. Reuses `CampaignService` (`CampaignKind.JourneyStep`), `EmailSendingService` (`Akka.NET` + Fluid + SMTP/simulated delivery), and `AnalyticsService` (`/campaigns/:id/analytics`) without duplicating rendering or tracking pipelines.
4. Provides deterministic re-enrollment (`OnceEver` vs `AllowAfterCompletion`), orphan lease recovery, best-effort Kafka dispatch reconciliation, immutable version snapshots with graceful version drain, and live SSE node telemetry.

---

## Decision

### 1. Dedicated `InboxHero.JourneyService` Backed by SQL Server (`JourneyDb`)

We introduce a dedicated microservice **`InboxHero.JourneyService`** (`net11.0`, ports `5118`/`5119`, YARP route `/api/journeys`) backed by **SQL Server** (`inboxHero-JourneyDb`):

- **Graph Definition Storage**: Stored as validated JSON (`JourneyGraphDefinition`) serialized via `JourneyServiceJsonContext` on `Journeys.DraftDefinitionJson` and frozen into immutable `JourneyVersions.GraphJson` snapshots on publish.
- **Selective SQL Server Temporal Tables**: Enable `.IsTemporal()` (`JourneyHistory` with `ValidFrom`/`ValidTo`) **only** on `Journeys` to provide a zero-boilerplate lifecycle and edit audit trail (`GET /journeys/{id}/history` behind `IJourneyHistoryReader`). Keep `JourneyVersions`, `JourneyEnrollments`, `JourneyStepExecutions`, and `OutboxMessages` non-temporal to avoid ~1M-row write amplification inside `WITH (UPDLOCK, ROWLOCK, READPAST)` claim transactions and because temporal history tables cannot enforce unique idempotency constraints.
- **Deterministic Concurrency & Worker Claiming**:
  - `UNIQUE (TenantId, JourneyId, ContactId, EnrollmentNumber)` enforces `OnceEver` (`EnrollmentNumber = 1`) and monotonic `AllowAfterCompletion` (`previousMax + 1`) at the storage engine without deadlocks.
  - Filtered unique index `WHERE [Status] IN (0, 1, 2, 3)` prevents concurrent active runs for the same contact in a journey.
  - `UNIQUE (EnrollmentId, NodeId, Outcome)` on `JourneyStepExecutions` guarantees idempotent step execution and prevents duplicate email queuing on crash recovery or Kafka redelivery.
  - `JourneyWakeWorker` claims due delays, `15m` `AwaitingEmailDispatch` reconciliations, and `2m` expired `Processing` leases via `WITH (UPDLOCK, ROWLOCK, READPAST)`.

### 2. Evergreen `CampaignKind.JourneyStep` & Non-Destructive Dispatch

- `Campaign` in `InboxHero.CampaignService` gains `CampaignKind` (`Broadcast = 0`, `JourneyStep = 1`), nullable `SegmentId`, and optional `JourneyId`.
- `EmailSendingService` adds `JourneyBatchCoordinatorActor` / `JourneyBatchWorkerActor` consuming `JourneyEmailBatchQueuedEvent` from `journey-events`, lazily re-hydrating evicted Redis templates via `CampaignService.EnsureJourneyStepCacheHydrated`, propagating `Guid? JourneyEnrollmentId` onto `EmailSentEvent`/`EmailFailedEvent`, deleting **only** per-batch Redis keys (never shared template/metadata/links keys), and emitting `JourneyBatchEmailsCompletedEvent`.
- `AnalyticsService` scopes `AnalyticsEvents.Id` by `JourneyEnrollmentId` when present (supporting `AllowAfterCompletion` re-enrollments) and incrementally upserts `CampaignRecipients` (`ON CONFLICT DO NOTHING`).

### 3. Race-Free Trigger & Condition Evaluation

- Demographic and typed custom-field `Criteria` trees are evaluated deterministically in memory via `ContactCriteriaEvaluator` against `ContactSearchDocument` payloads on `contact-events`, eliminating Elasticsearch refresh races.
- Engagement conditions (`HasOpened`, `HasClickedAnyLink`, `HasClickedSpecificLink`) and `CampaignCompleted` delivered recipients are queried authoritatively against PostgreSQL via `AnalyticsService` gRPC (`JourneyEngagementService`).

---

## Alternatives Considered and Rejected

### 1. Cosmos DB Gremlin Graph API
- **Rejected**: InboxHero journeys are bounded acyclic DAGs (`<= 50` nodes) evaluated per-contact in memory, not open-ended social graph traversals. Gremlin adds a new database engine, lacks relational `UPDLOCK/READPAST` timer claiming, cannot enforce cross-row unique active enrollment / step idempotency constraints, and increases operational cost.

### 2. Akka.Persistence (Event-Sourced Long-Lived Actors per Enrollment)
- **Rejected**: Holding 100k+ long-lived sleeping actors across multi-day `Delay` nodes requires passivation, persistence journal snapshots, cluster sharding, and complex ad-hoc querying for the Enrollments and Per-Node Metrics UIs. Relational SQL Server rows + `JourneyWakeWorker` (`UPDLOCK/READPAST`) give instant indexed queries, trivial horizontal scaling, and 0 idle memory footprint.

### 3. Azure Durable Functions
- **Rejected**: Durable Functions orchestrations run in the separate `InboxHero.AzureFunctions` host, complicating real-time Kafka consumption, `ChannelSubscriberHub` SSE streaming, and version-drain semantics where in-flight enrollments must continue on frozen `JourneyVersion N` while new enrollments enter `Version N+1`.

---

## Consequences

- **Positive**: Clean domain boundary, deterministic idempotency and concurrency guarantees, zero idle memory for long delays, full reuse of `CampaignService` / `EmailSendingService` / `AnalyticsService`, and automatic temporal audit history on `Journeys`.
- **Trade-Offs**: Adds one SQL Server database (`JourneyDb`), one Kafka topic pair (`journey-events` / `journey-events-dlq`), and internal gRPC calls to `CampaignService`, `SegmentationService`, `AnalyticsService`, and `ContactManagementApi`.
