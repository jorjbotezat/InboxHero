# ADR 0004: Stateful Akka.NET Actor Hierarchies for Email Dispatch and Staged CSV Contact Imports

- **Status:** Accepted
- **Date:** 2026-12-03
- **Services Affected:** `InboxHero.EmailSendingService`, `InboxHero.CampaignService`, `InboxHero.ContactManagementApi`

---

## 1. Context & Problem Statement

Two core workflows in InboxHero are **long-running, stateful, concurrent fan-out pipelines** with strict ordering, backpressure, and failure-isolation requirements:

1. **Campaign Email Dispatch (`EmailSendingService`):** Sending 100k+ personalized HTML emails per campaign requires hydrating recipients, parsing a Fluid template once, claiming batches atomically with backpressure, keeping persistent MailKit SMTP connections serialized per socket (since `MailKit.SmtpClient` does not support concurrent sends on one connection), protecting the SMTP server with a circuit breaker, supporting live pause/resume/cancel commands, and recovering in-flight recipients if a worker crashes.
2. **Staged CSV Contact Import (`ContactManagementApi`):** Importing large CSV files requires AI/vector column mapping, staging thousands of rows, validating/merging against Cosmos DB (`ContactManagementDbContext`) across a worker pool, **serializing duplicate emails within the same CSV** so concurrent workers do not race on creating the same contact, tracking per-row conflict state for interactive user resolution, and streaming live progress counters over Server-Sent Events (SSE).

Handling these in HTTP request threads or naive `Task.Run` / `BackgroundService` loops creates tangled `SemaphoreSlim`/`ConcurrentDictionary` lock contention, unbounded memory queues, and fragile crash recovery.

---

## 2. Decision & Architecture

We use **Akka.NET actor hierarchies** hosted via `Akka.Hosting` (`AddAkka`, `IRequiredActor<T>`, `DependencyResolver`) for both workflows:

- **Single-Threaded Mailbox State:** Coordinator actors (`CampaignCoordinatorActor`, `CsvImportJobActor`) track in-flight counters, pause flags, and de-duplication queues without locks.
- **Explicit Supervision & Isolation:** Parent coordinators (`TenantCoordinatorActor`, `ImportCoordinatorActor`) isolate each campaign or import job into its own child actor (`Directive.Stop` on parent failure so counters aren't silently reset; `Directive.Restart` on worker pools).
- **`PipeTo` + `IWithStash` + `IWithTimers`:** Async I/O (`Task`) completes safely back into actor mailboxes via `PipeTo(Self)`, while FSM states (`Become*`) + `Stash` + `Timers` manage socket lifecycles and exponential backoff retries.

---

### Workflow 1: Campaign Email Dispatch (`EmailSendingService`)

```mermaid
flowchart TB
    CampSvc["CampaignService (CampaignStartingDomainEventHandler)"] -->|"gRPC StreamSegmentContacts"| Redis["Redis (campaign:contacts, :pending, :htmltemplate, :metadata, :links)"]
    CampSvc -->|"Kafka: campaigns-events (CampaignStartedDomainEvent)"| KafkaHandler["CampaignStartedDomainEventHandler (validates cache keys)"]
    KafkaHandler -->|"Tell(StartCampaignProcessing)"| TenantCoord["TenantCoordinatorActor (Directive.Stop)"]
    TenantCoord -->|"Child per CampaignId"| CampCoord["CampaignCoordinatorActor (Backpressure, Lua Claims, Counters)"]

    CampCoord -->|"AppConfig Refresh + RequeueInFlightContactsAsync"| Redis
    CampCoord -->|"SPOP -> :inflight (Lua) + HMGET"| Redis
    CampCoord -->|"RoundRobinPool (InFlight < MaxInFlight)"| Sender["EmailSenderActor FSM (Disconnected / Connecting / Connected / Sending)"]

    Sender -->|"Fluid Render + HMAC Pixel/Links"| Replacer["TemplateFieldReplacer + TrackingUrlSigner"]
    Sender -->|"Shared CircuitBreaker (10 failures / 60s)"| Smtp["MailKitEmailSmtpClient (Mailpit) or SimulatedEmailSmtpClient"]
    Sender -->|"Kafka: email-events (EmailSentEvent / EmailFailedEvent)"| KafkaOut["KafkaEmailEventPublisher"]
    Sender -->|"EmailSendResult"| CampCoord
    CampCoord -->|"SREM :inflight + CampaignEmailsCompletedEvent"| KafkaOut
```

#### Step-by-Step Walkthrough

1. **Pre-Hydration & Key Validation:**
   - When a campaign starts, [`CampaignStartingDomainEventHandler.cs`](../../src/Services/InboxHero.CampaignService/EventHandlers/CampaignStartingDomainEventHandler.cs) in `CampaignService` streams matching contacts from `SegmentationService` via gRPC into Redis (`campaign:contacts:{tenantId}:{campaignId}` Hash and `campaign:contacts:pending:{tenantId}:{campaignId}` Set), extracts links with `HtmlLinkExtractor`, caches template/metadata/links, and emits `CampaignStartedDomainEvent`.
   - In `EmailSendingService`, [`CampaignStartedDomainEventHandler.cs`](../../src/Services/InboxHero.EmailSendingService/EventHandlers/CampaignStartedDomainEventHandler.cs) verifies every Redis cache key matches the exact `{prefix}:{tenantId}:{campaignId}` format (defending against cross-tenant key injection) before sending `StartCampaignProcessing` to [`TenantCoordinatorActor.cs`](../../src/Services/InboxHero.EmailSendingService/Actors/TenantCoordinatorActor.cs).
2. **Per-Campaign Coordination & Crash Recovery ([`CampaignCoordinatorActor.cs`](../../src/Services/InboxHero.EmailSendingService/Actors/CampaignCoordinatorActor.cs)):**
   - `TenantCoordinatorActor` spawns one `CampaignCoordinatorActor` child per `CampaignId` with `SupervisorStrategy = Directive.Stop` (preventing silent counter resets; a subsequent message recreates the actor).
   - On `StartCampaignProcessing`, `LoadCampaignDataAsync()` refreshes Azure App Configuration (`EmailSending:Sentinel` and feature flags `SimulateEmailDelivery` / `SimulateEngagement` seeded by [`AppConfigurationBootstrapHostedService.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/AppConfigurationBootstrapHostedService.cs)) and calls `RequeueInFlightContactsAsync` in [`RedisContactRepository.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/RedisContactRepository.cs). A Lua script (`RequeueInFlightLuaScript`) atomically `SUNIONSTORE`s any orphaned `:inflight` contacts back into `:pending` from a prior crash.
   - `TemplateFieldReplacer.ParseTemplate` parses the HTML into an immutable, thread-safe `Fluid.IFluidTemplate` **once** per campaign and creates a `RoundRobinPool` of `EmailSenderActor` workers (`SenderPoolSize` = 50 SMTP / 250 simulated by default in [`EmailSendingSettings.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/EmailSendingSettings.cs)).
3. **Lua Atomic Claiming & Backpressure:**
   - `CampaignCoordinatorActor` caps mailbox growth using `MaxInFlight = Math.Max(_activePoolSize * 4, _activeBatchSize * 2)`. It only triggers `ClaimNextBatchAsync` when `InFlight < MaxInFlight` and not `_paused`.
   - `ClaimBatchLuaScript` atomically `SPOP`s up to `_activeBatchSize` IDs from `pending`, adds them to `:inflight` (24h TTL), and fetches payloads in a single `HMGET`.
   - As `EmailSendResult` arrives, `CampaignCoordinatorActor` batches `AcknowledgeContactsAsync` (`SREM` from `:inflight`), handles `PauseCampaignProcessing` / `ResumeCampaignProcessing` / `CancelCampaignProcessing` (draining in-flight messages cleanly before finishing), and upon completion emits `CampaignEmailsCompletedEvent` and sets a **1-hour TTL** on `contactsKey` (rather than immediate deletion) so `AnalyticsService` can finish copying recipients into PostgreSQL.
4. **Connection-Safe SMTP FSM, Circuit Breaker & Tracking ([`EmailSenderActor.cs`](../../src/Services/InboxHero.EmailSendingService/Actors/EmailSenderActor.cs)):**
   - Each `EmailSenderActor` manages one `IEmailSmtpClient` (`MailKitEmailSmtpClient` or `SimulatedEmailSmtpClient`) via a 5-state Akka FSM (`BecomeDisconnected` → `BecomeConnecting` → `BecomeWaitingRetry` → `BecomeConnected` → `BecomeSending`) using `IWithStash` and `IWithTimers` (`5s` reconnect backoff). Stashing during `Connecting` and `Sending` guarantees MailKit's single-socket connection is never accessed concurrently.
   - All `EmailSenderActor` instances share one `Akka.Pattern.CircuitBreaker` (`maxFailures: 10`, `callTimeout: 30s`, `resetTimeout: 60s` configured in [`Program.cs`](../../src/Services/InboxHero.EmailSendingService/Program.cs)). Recipient rejections (`SmtpCommandException` where `StatusCode != ServiceNotAvailable`) are caught inside the breaker lambda and returned cleanly so invalid recipient addresses do **not** trip the server-health breaker.
   - [`TemplateFieldReplacer.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/TemplateFieldReplacer.cs) rejects `<script`, `javascript:`, and `on*=` inline handlers, renders per-contact Fluid variables with HTML encoding, injects HMAC-SHA256 signed click URLs (`{{link_0}}`, etc. via [`TrackingUrlSigner.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/TrackingUrlSigner.cs)), and appends the 1×1 open-tracking pixel before `</body>`.
   - [`KafkaEmailEventPublisher.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/KafkaEmailEventPublisher.cs) emits `EmailSentEvent` / `EmailFailedEvent` to `email-events` (best-effort so a Kafka hiccup never marks a delivered email as failed). In simulation mode (`SimulateEngagement`), [`SimulatedEngagementGenerator.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/SimulatedEngagementGenerator.cs) drives synthetic opens and clicks via gRPC to `AnalyticsService`.

---

### Workflow 2: Staged CSV Contact Import (`ContactManagementApi`)

```mermaid
flowchart TB
    Upload["POST /contacts/import/stage (CSV + Mappings)"] --> StageCmd["StageCsvImportCommandHandler"]
    StageCmd -->|"Learn confirmed column mappings"| PgVector["PostgreSQL pgvector (CsvColumnVectorDbContext)"]
    StageCmd -->|"Batch Upsert (CsvImportJobs & CsvImportStaging)"| Tables["Azure Table Storage"]
    StageCmd -->|"CsvImportJobDispatcher (Kafka + Direct Tell)"| ImportCoord["ImportCoordinatorActor (Directive.Stop)"]

    ImportCoord -->|"Child: import-job-{tenantId:N}-{jobId:N}"| JobActor["CsvImportJobActor"]
    JobActor -->|"Load Pending Rows"| Tables
    JobActor -->|"De-duplicate in-flight emails (_inFlightEmails + _deferredByEmail)"| Pool["RoundRobinPool(5): ContactRowProcessorActor"]

    Pool -->|"Create Async DI Scope per Row"| RowProc["CsvImportRowProcessor"]
    RowProc -->|"Create / Merge / Replace Contact"| Cosmos["Cosmos DB (Contacts + Outbox)"]
    RowProc -->|"Mark Conflict + Snapshot JSON"| Tables
    RowProc -->|"StagedRowProcessedResult"| JobActor

    JobActor -->|"Batch Delete Processed Rows (50)"| Tables
    JobActor -->|"Publish Snapshot"| Broadcaster["CsvImportProgressBroadcaster (ChannelSubscriberHub)"]
    Broadcaster -->|"SSE: import-progress"| SSE["GET /contacts/import/{jobId}/stream"]
```

#### Step-by-Step Walkthrough

1. **AI Mapping & Staging ([`StageCsvImportCommand.cs`](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Import/Stage/StageCsvImportCommand.cs)):**
   - Prior to staging, [`CsvColumnAiMapper.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvColumnAiMapper.cs) matches CSV headers against tenant history in PostgreSQL `pgvector` (`CsvColumnVectorDbContext` HNSW index, cosine similarity `>= 0.85`) and falls back to Gemini chat/embeddings for unseen headers.
   - `StageCsvImportCommandHandler` persists user-confirmed mappings back to `pgvector`, optionally adds `NewCustomField` definitions to the tenant's `ContactSchema` in Cosmos DB, streams CSV rows in batches (`AzureTableBatchHelper.MaxBatchSize`) into `CsvImportStaging` (partitioned by `{tenantId}_{jobId}`), writes [`CsvImportJobEntity.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/Entities/CsvImportJobEntity.cs) (`Status = Staged`) to `CsvImportJobs`, and invokes [`CsvImportJobDispatcher.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvImportJobDispatcher.cs) (publishing `ContactImportJobQueuedEvent` to `contact-import-events` and telling `ImportCoordinatorActor`).
2. **Job Coordination & Per-Email Race Protection ([`CsvImportJobActor.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/Actors/CsvImportJobActor.cs)):**
   - [`ImportCoordinatorActor.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/Actors/ImportCoordinatorActor.cs) spawns one `CsvImportJobActor` per `(tenantId, jobId)`.
   - `CsvImportJobActor` transitions the job to `Processing`, loads the tenant's `ContactSchema` and `Pending` [`CsvImportStagingEntity.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/Entities/CsvImportStagingEntity.cs) rows, and starts a `RoundRobinPool(5)` of [`ContactRowProcessorActor.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/Actors/ContactRowProcessorActor.cs) workers.
   - **Critical Invariant — Per-Email Serialization:** Before telling the pool to process a row, `DispatchOrDeferRow` normalizes the email and checks `_inFlightEmails`. If the same email is already in-flight on another worker, the duplicate row is queued in `_deferredByEmail[emailKey]` and only dispatched when `ReleaseEmailAndDispatchDeferred` runs on `StagedRowProcessedResult`. This eliminates Cosmos DB duplicate-contact races while keeping distinct emails fully parallel across the 5-actor pool.
3. **Scoped Row Execution & Conflict Staging ([`CsvImportRowProcessor.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvImportRowProcessor.cs)):**
   - Each `ContactRowProcessorActor` creates a fresh `IServiceScopeFactory.CreateAsyncScope()` per message so `ContactManagementDbContext` (Cosmos DB) is never shared across concurrent threads or reused across stale change-tracker states.
   - Depending on `DuplicateHandlingMode`:
     - New emails create a `Contact` in Cosmos DB (`RowOutcome.Created`).
     - Existing emails either `SkipAll` (`Skipped`), `MergeAll`/`ReplaceAll` (`Updated`), or in `AskPerContact` mode update the staging entity to `Status = Conflict` with `ExistingContactSnapshotJson` (`RowOutcome.Conflict`).
4. **Batched Cleanup, Conflict Resolution & Real-Time SSE Progress:**
   - Processed (`Created`/`Updated`/`Skipped`) staging rows are buffered in `_pendingDeletes` and deleted in Table Storage batches of 50 (`DeleteFlushBatchSize`) to minimize Azurite/Table Storage round-trips.
   - If `_conflictCount > 0`, the job finishes in `AwaitingConflictResolution`; users resolve conflicts later via [`ResolveCsvImportConflictsCommand.cs`](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Import/ResolveConflicts/ResolveCsvImportConflictsCommand.cs). Abandoned conflict jobs older than 7 days (`ExpiresAt`) are purged hourly by [`CsvImportCleanupWorker.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvImportCleanupWorker.cs).
   - Every progress tick publishes to [`CsvImportProgressBroadcaster.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvImportProgressBroadcaster.cs) (backed by `ChannelSubscriberHub`), which [`StreamCsvImportProgressEndpoint.cs`](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Import/StreamProgress/StreamCsvImportProgressEndpoint.cs) streams to the Angular UI via SSE (`GET /contacts/import/{jobId:guid}/stream`, event `import-progress`).

---

## 3. Trade-Offs & Alternatives Considered

| Choice | Alternative Considered | Rationale & Trade-Offs |
| :--- | :--- | :--- |
| **Akka.NET Actor Hierarchies (`CampaignCoordinatorActor` / `CsvImportJobActor`)** | Raw `BackgroundService` + `System.Threading.Channels` + `ConcurrentDictionary` | **Why chosen:** Gives lock-free state machines (`Become*` + `Stash` for MailKit sockets, `_inFlightEmails` deferral in CSV imports), hierarchical supervision (`Stop` vs `Restart`), and clean async-to-message bridging (`PipeTo`). **Caveat:** Actor state (e.g., `_emailsSent`, `_deferredByEmail`) lives in memory per node; horizontal scaling requires externalizing/partitioning work (handled in email dispatch via Redis Lua sets, and in CSV import via Table Storage `Pending` rows). |
| **Redis Lua Batch Claiming (`SPOP` + `:inflight`)** | Pushing 100k individual `SendEmail` messages directly into a Kafka topic or Akka mailbox | **Why chosen:** Keeps Akka mailboxes small (`InFlight < MaxInFlight`), enables instant pause/cancel without draining 100k queued messages, and survives worker crashes via `RequeueInFlightContactsAsync`. **Caveat:** Requires Redis to hold the campaign's working contact payload cache for the duration of dispatch (+ 1h TTL for `AnalyticsService`). |
| **Azure Table Storage Staging for CSV Imports** | Storing unvalidated CSV rows directly in Cosmos DB or holding the CSV stream in memory | **Why chosen:** Cheap, partitioned key-value staging (`PartitionKey = {tenantId}_{jobId}`) decouples upload from processing, keeps Cosmos DB RUs focused on clean contacts, and preserves conflict snapshots for up to 7 days. **Caveat:** Adds Azurite/Table Storage dependency and requires batch deletion (`AzureTableBatchHelper`) + `CsvImportCleanupWorker` to keep storage bounded. |

---

## 4. Key Code References

| Component | Purpose | File |
| :--- | :--- | :--- |
| Email Sending Host & Breaker | Configures `EmailSendingSystem`, App Config refresh, Kafka, and shared `CircuitBreaker` | [`Program.cs`](../../src/Services/InboxHero.EmailSendingService/Program.cs), [`AppConfigurationBootstrapHostedService.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/AppConfigurationBootstrapHostedService.cs) |
| Campaign Pre-Hydration & Trigger | Hydrates Redis from gRPC and validates cache keys before telling `TenantCoordinatorActor` | [`CampaignStartingDomainEventHandler.cs`](../../src/Services/InboxHero.CampaignService/EventHandlers/CampaignStartingDomainEventHandler.cs), [`CampaignStartedDomainEventHandler.cs`](../../src/Services/InboxHero.EmailSendingService/EventHandlers/CampaignStartedDomainEventHandler.cs) |
| Email Dispatch Actors | Parent supervisor, backpressured campaign coordinator, and MailKit SMTP FSM worker | [`TenantCoordinatorActor.cs`](../../src/Services/InboxHero.EmailSendingService/Actors/TenantCoordinatorActor.cs), [`CampaignCoordinatorActor.cs`](../../src/Services/InboxHero.EmailSendingService/Actors/CampaignCoordinatorActor.cs), [`EmailSenderActor.cs`](../../src/Services/InboxHero.EmailSendingService/Actors/EmailSenderActor.cs) |
| Redis Lua & Template Rendering | Atomic `SPOP`/`:inflight` Lua scripts, Fluid rendering, HMAC tracking, Kafka publisher | [`RedisContactRepository.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/RedisContactRepository.cs), [`TemplateFieldReplacer.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/TemplateFieldReplacer.cs), [`TrackingUrlSigner.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/TrackingUrlSigner.cs), [`KafkaEmailEventPublisher.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/KafkaEmailEventPublisher.cs) |
| SMTP & Engagement Simulation | MailKit client, simulated SMTP bounce generator, simulated open/click gRPC generator | [`MailKitEmailSmtpClient.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/Smtp/MailKitEmailSmtpClient.cs), [`SimulatedEmailSmtpClient.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/Smtp/SimulatedEmailSmtpClient.cs), [`SimulatedEngagementGenerator.cs`](../../src/Services/InboxHero.EmailSendingService/Infrastructure/SimulatedEngagementGenerator.cs) |
| CSV Staging & AI Mapping | AI/`pgvector` header mapping, Table Storage staging, job dispatch | [`StageCsvImportCommand.cs`](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Import/Stage/StageCsvImportCommand.cs), [`CsvColumnAiMapper.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvColumnAiMapper.cs), [`CsvImportJobDispatcher.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvImportJobDispatcher.cs), [`ContactImportJobQueuedEventHandler.cs`](../../src/Services/InboxHero.ContactManagementApi/EventHandlers/ContactImportJobQueuedEventHandler.cs) |
| CSV Import Actors & Row Logic | Coordinator, job actor with email deferral, scoped worker actor, Cosmos row processor | [`ImportCoordinatorActor.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/Actors/ImportCoordinatorActor.cs), [`CsvImportJobActor.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/Actors/CsvImportJobActor.cs), [`ContactRowProcessorActor.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/Actors/ContactRowProcessorActor.cs), [`CsvImportRowProcessor.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvImportRowProcessor.cs) |
| Conflicts, Cleanup & SSE | User conflict resolution, 7-day expiry cleanup, SSE progress streaming | [`ResolveCsvImportConflictsCommand.cs`](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Import/ResolveConflicts/ResolveCsvImportConflictsCommand.cs), [`CsvImportCleanupWorker.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvImportCleanupWorker.cs), [`CsvImportProgressBroadcaster.cs`](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvImportProgressBroadcaster.cs), [`StreamCsvImportProgressEndpoint.cs`](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Import/StreamProgress/StreamCsvImportProgressEndpoint.cs) |
