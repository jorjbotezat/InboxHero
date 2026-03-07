# Build EmailSendingService — Agent Orchestration Checklist

Use this as a step-by-step guide. Copy each prompt block into GitHub Copilot Chat,
prefixed with the specified `@agent-name`. Complete each step before moving to the next.

> **Implementation guide:** `docs/email-sending-service/implementation-guide.md` (Steps 1–15)
> contains full code listings. Reference it in every prompt so agents stay grounded.

---

## Prerequisites

- [ ] All agents are visible in Copilot Chat (`@` dropdown shows 12 agents)
- [ ] You're on a feature branch: `git checkout -b feature/email-sending-service`
- [ ] Aspire AppHost runs: `dotnet run --project src/Aspire/InboxHero.AppHost`
- [ ] Node.js 20+ is installed (required for Angular frontend)

---

## Codebase Context (what already exists)

Before starting, know what's **already implemented** upstream:

| What | Where | Status |
|---|---|---|
| `CampaignStartingDomainEvent` | `src/Services/InboxHero.CampaignService/Events/` | ✅ Exists — triggers Redis caching |
| `CampaignStartingDomainEventHandler` | `src/Services/InboxHero.CampaignService/EventHandlers/` | ✅ Exists — caches contacts, template, metadata, links, segment to Redis |
| `CampaignStartedDomainEvent` | `src/Services/InboxHero.CampaignService/Domain/CampaignDomainEvents.cs` | ✅ Exists — carries Redis cache keys |
| `HtmlLinkExtractor.ExtractAndReplace()` | `src/Services/InboxHero.CampaignService/Helpers/` | ✅ Exists — rewrites `<a href>` to `{{link_N}}` |
| `ExtractedLink(LinkId, OriginalUrl, Position)` | `src/Services/InboxHero.CampaignService/Helpers/HtmlLinkExtractor.cs` | ✅ Exists |
| `CachedCampaignTemplate` | `src/Shared/InboxHero.Shared.Contracts/Campaigns/` | ✅ Exists — `TemplateId` + `HtmlTemplate` |
| `CachedCampaignMetadata` | `src/Shared/InboxHero.Shared.Contracts/Campaigns/` | ✅ Exists — `FromName`, `FromEmail`, `Subject`, `Name` |
| `ContactSearchDocument` | `src/Shared/InboxHero.Shared.Contracts/Contacts/` | ✅ Exists — contact data stored in Redis Hash |
| `ContactProcessingStatus` | `src/Shared/InboxHero.Shared.Contracts/Contacts/` | ✅ Exists — `NotProcessed`, `Processing`, `Processed`, `Failed` — **not stored in Redis hash fields**; the pending Set (`campaign:contacts:pending:{tenantId}:{campaignId}`) acts as the claim queue |
| `KafkaEventsHandler` | `src/Shared/InboxHero.Shared/Kafka/` | ✅ Exists — `BackgroundService` with `OutboxEnvelope` deserialization |
| `OutboxEventTypeResolver` | `src/Shared/InboxHero.Shared/Outbox/` | ✅ Exists — maps event type strings to CLR types |
| `TopicNames` | `src/Aspire/InboxHero.Shared.Aspire/` | ✅ Exists — needs `EmailEvents`, `EmailEventsDlq`, `EmailDeadLetter` added |
| `ResourceNames` | `src/Aspire/InboxHero.Shared.Aspire/` | ✅ Exists — needs `EmailSendingService` added to `Services` |

### Redis Key Patterns (set by CampaignStartingDomainEventHandler)

The `CampaignStartedDomainEvent` carries these keys directly — read them from the event, **do not reconstruct them**:

| Event Property | Redis Key Pattern | Redis Type | Content |
|---|---|---|---|
| `CacheContactsKey` | `campaign:contacts:{tenantId}:{campaignId}` | Hash | key=contactId, value=serialized `ContactSearchDocument` |
| `CacheContactsPendingKey` | `campaign:contacts:pending:{tenantId}:{campaignId}` | Set | contactIds not yet claimed — use `SPOP N` to atomically claim a batch |
| `CacheHtmlTemplateKey` | `campaign:htmltemplate:{tenantId}:{campaignId}` | String | JSON `CachedCampaignTemplate` (already link-rewritten with `{{link_N}}`) |
| `CacheLinksKey` | `campaign:links:{tenantId}:{campaignId}` | String | JSON array of `ExtractedLink` |
| `CacheMetadataKey` | `campaign:metadata:{tenantId}:{campaignId}` | String | JSON `CachedCampaignMetadata` |
| `CacheSegmentedKey` | `campaign:segmentation:{tenantId}:{segmentId}` | String | Serialized segment definition |

> **⚠️ CampaignStartingDomainEventHandler must be updated** as part of this build: it must also write `SADD campaign:contacts:pending:{tenantId}:{campaignId} {contactId...}` alongside each HSET batch. Without the pending Set, `ClaimNextBatchAsync` has no atomic claim mechanism.

### Event Flow (already wired upstream)

```
Timer (AzureFunctions) → CampaignScheduledAt reached
  → Kafka campaigns-events: CampaignStartingDomainEvent
    → CampaignService handles internally:
        1. campaign.Starting()
        2. Cache contacts (gRPC stream → Redis Hash)
        3. Cache template (gRPC → HtmlLinkExtractor → Redis)
        4. Cache metadata + segment → Redis
        5. campaign.Start() → CampaignStartedDomainEvent (with cache keys) → Outbox → Kafka

    → EmailSendingService consumes CampaignStartedDomainEvent: ← YOU BUILD THIS
        1. Read cache keys from the event
        2. Read contacts, template, links, metadata from Redis
        3. Parse template ONCE with Fluid
        4. For each contact: render HTML, append tracking pixel, send via SMTP
        5. Produce EmailSentEvent / EmailFailedEvent to email-events Kafka topic
        6. When all done: produce CampaignEmailsCompletedEvent
```

---

## Step 1 — Architecture Review

**Agent:** `@architecture-agent`

```
Validate the EmailSendingService design against the implementation guide
(docs/email-sending-service/implementation-guide.md).

The CampaignStartedDomainEvent already carries Redis cache keys:
  CacheMetadataKey, CacheContactsKey, CacheSegmentedKey, CacheHtmlTemplateKey, CacheLinksKey
(see src/Services/InboxHero.CampaignService/Domain/CampaignDomainEvents.cs)

The CampaignStartingDomainEventHandler already populates Redis:
  - contacts via gRPC streaming → Redis Hash (HSET per contact)
  - template via gRPC → HtmlLinkExtractor.ExtractAndReplace() → Redis String
  - links, metadata, segment → Redis Strings
(see src/Services/InboxHero.CampaignService/EventHandlers/CampaignStartingDomainEventHandler.cs)

Map the complete event flow from CampaignStartedDomainEvent through EmailSendingService
to the email-events Kafka topic. What Aspire resources, Kafka topics, and service references
does the EmailSendingService need?
```

**Expected output:** Validated event flow, confirmed Aspire resource list.

- [ ] Done — event flow validated, no gaps found

---

## Step 2 — Register Infrastructure in AppHost

**Agent:** `@devops-agent`

```
Register the EmailSendingService in the Aspire AppHost following implementation-guide.md Step 2.

Changes needed:
1. src/Aspire/InboxHero.AppHost/Program.cs:
   - Add Mailpit container: axllent/mailpit:latest, SMTP on port 1025, UI on port 8025,
     ContainerLifetime.Persistent
   - Add EmailSendingService project with: .WithReference(kafka), .WithReference(redis),
     .WithReference(mailpit.GetEndpoint("smtp")), .WaitFor() for each
   - Add .EnsureTopicExists() for email-events, email-events-dlq, email-dead-letter

2. src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs:
   - Add to Services class: EmailSendingService = "inboxhero-emailsendingservice"

3. src/Aspire/InboxHero.Shared.Aspire/TopicNames.cs:
   - Add: EmailEvents = "email-events"
   - Add: EmailEventsDlq = "email-events-dlq"
   - Add: EmailDeadLetter = "email-dead-letter"

4. Directory.Packages.props — add centrally managed versions:
   - Akka (1.5.*), Akka.Hosting (1.5.*), Akka.Hosting.Hosting (1.5.*)
   - MailKit (4.*), MimeKit (4.*)
   - Fluid.Core (latest stable)

Follow the existing patterns in Program.cs (see how analyticsService and campaignService
are registered). Use EnsureTopicExists (not manual topic creation).
```

**Expected output:** Updated `Program.cs`, `ResourceNames.cs`, `TopicNames.cs`, `Directory.Packages.props`.

**Verify:**
```bash
dotnet build src/Aspire/InboxHero.AppHost
```

- [ ] Done — AppHost builds, Mailpit container reference added

---

## Step 3 — Scaffold the Project

**Agent:** `@backend-engineering-agent`

```
Create the EmailSendingService project following implementation-guide.md Step 1.

1. Create src/Services/InboxHero.EmailSendingService/InboxHero.EmailSendingService.csproj:
   - SDK: Microsoft.NET.Sdk.Web
   - NuGet (versions from Directory.Packages.props): Akka, Akka.Hosting, Akka.Hosting.Hosting,
     MailKit, MimeKit, Fluid.Core, Aspire.Confluent.Kafka, Aspire.StackExchange.Redis, MediatR
   - ProjectReferences: ServiceDefaults, Shared, Shared.Kernel, Shared.Contracts

2. Create Program.cs following implementation-guide.md Step 12 and the AnalyticsService pattern
   (see src/Services/InboxHero.AnalyticsService/Program.cs):
   - builder.AddServiceDefaults()
   - builder.AddRedisClient(ResourceNames.Redis)
   - builder.AddKafkaConsumer (group: "email-sending-consumer")
   - builder.AddKafkaProducer
   - builder.Services.AddMediatR (register from assembly)
   - builder.Services.AddSingleton<OutboxEventTypeResolver> (register CampaignStartedDomainEvent)
   - builder.Services.AddHostedService<KafkaEventsHandler> for TopicNames.CampaignEvents
   - Akka.NET hosting setup (AddAkka)

3. Add to solution: dotnet sln add src/Services/InboxHero.EmailSendingService/...

Do NOT add controller endpoints — this is a headless Kafka consumer + actor system.
```

**Expected output:** New project, builds, appears in Aspire dashboard.

**Verify:**
```bash
dotnet build
dotnet run --project src/Aspire/InboxHero.AppHost
# Check Aspire dashboard: EmailSendingService should appear (may not be healthy yet)
```

- [ ] Done — project scaffolded, builds, shows in Aspire

---

## Step 4 — Define Actor Messages + Kafka Integration Events

**Agent:** `@email-sending-agent`

```
Create actor messages and Kafka integration events following implementation-guide.md Steps 3–4.

Actor Messages in src/Services/InboxHero.EmailSendingService/Actors/Messages/:
- StartCampaignProcessing(CampaignId, TenantId) — from Kafka handler → coordinator
- PauseCampaignProcessing(CampaignId, TenantId) — from Kafka handler → coordinator; stops ProcessNextBatch loop, lets in-flight sends complete
- ResumeCampaignProcessing(CampaignId, TenantId) — from Kafka handler → coordinator; resumes loop
- CancelCampaignProcessing(CampaignId, TenantId) — from Kafka handler → coordinator; stops loop, publishes CampaignEmailsCompletedEvent, cleans up Redis
- ProcessNextBatch(CampaignId) — coordinator self-schedules next Redis SPOP batch
- SendEmail(CampaignId, TenantId, Contact, FromName, FromEmail, Subject,
            IFluidTemplate ParsedTemplate, IReadOnlyList<ExtractedLink> Links)
- EmailSendResult(CampaignId, TenantId, ContactId, Email, Success, ErrorMessage?)

Kafka Integration Events in src/Services/InboxHero.EmailSendingService/Events/:
- EmailInProgressEvent(CampaignId, TenantId, ContactId, Email, Timestamp)
  — published BEFORE sending (so Analytics knows a send attempt started)
- EmailSentEvent(CampaignId, TenantId, ContactId, Email, SentAt)
- EmailFailedEvent(CampaignId, TenantId, ContactId, Email, Reason, FailedAt)
- CampaignEmailsCompletedEvent(CampaignId, TenantId, TotalRecipients, EmailsSent,
                                 EmailsFailed, CompletedAt)
  — consumed by CampaignService (to call campaign.Complete()) and AnalyticsService
    (to finalize campaign stats). Must be in InboxHero.Shared.Contracts.Campaigns/.

Use sealed records for all types. Use ContactSearchDocument (not CachedContact) for the
contact parameter in SendEmail — ContactSearchDocument already exists in Shared.Contracts.
```

**Expected output:** Message records + event records.

- [ ] Done

---

## Step 5 — Implement RedisContactRepository

**Agent:** `@email-sending-agent`

```
Implement IRedisContactRepository following implementation-guide.md Step 6.

Place in src/Services/InboxHero.EmailSendingService/Infrastructure/RedisContactRepository.cs.

Redis key patterns (reconstructed internally by the repository):
- campaign:contacts:{tenantId}:{campaignId} → Redis Hash (key=contactId, value=JSON ContactSearchDocument)
- campaign:contacts:pending:{tenantId}:{campaignId} → Redis Set (contactIds not yet claimed)
- campaign:htmltemplate:{tenantId}:{campaignId} → Redis String (JSON CachedCampaignTemplate)
- campaign:links:{tenantId}:{campaignId} → Redis String (JSON array of ExtractedLink)
- campaign:metadata:{tenantId}:{campaignId} → Redis String (JSON CachedCampaignMetadata)

Methods take (Guid tenantId, Guid campaignId) — the repository builds keys internally
using the same prefix constants as CampaignStartingDomainEventHandler:
- ClaimNextBatchAsync(Guid tenantId, Guid campaignId, int batchSize)
  → SPOP {batchSize} from the pending Set — atomically removes and returns N contactIds
    (safe for multiple replicas, no Lua script needed)
  → for each claimed contactId, HGET the contacts Hash to get the ContactSearchDocument
  → return empty list when Set is exhausted (all contacts have been dispatched)
- GetHtmlTemplateAsync(Guid tenantId, Guid campaignId) → string? (raw HTML)
- GetCampaignMetadataAsync(Guid tenantId, Guid campaignId) → CachedCampaignMetadata?
- GetExtractedLinksAsync(Guid tenantId, Guid campaignId) → IReadOnlyList<ExtractedLink>?
- DeleteCampaignCacheAsync(Guid tenantId, Guid campaignId)
  → DEL all campaign:* keys for this campaign (contacts Hash, pending Set, template, links, metadata)
  → called by CampaignCoordinatorActor after publishing CampaignEmailsCompletedEvent

Note: ContactProcessingStatus is NOT stored in the Redis Hash. The pending Set IS the queue.
Outcomes (sent/failed) are tracked in-memory by the coordinator actor.
Register as singleton in DI (IConnectionMultiplexer is singleton).
```

**Expected output:** `IRedisContactRepository` + `RedisContactRepository`.

- [ ] Done

---

## Step 6 — Implement TemplateFieldReplacer (Fluid)

**Agent:** `@email-sending-agent`

```
Implement TemplateFieldReplacer using Fluid.Core following implementation-guide.md Step 8.

Place in src/Services/InboxHero.EmailSendingService/Infrastructure/TemplateFieldReplacer.cs.

Two methods:
1. ParseTemplate(string html) → IFluidTemplate
   - Use FluidParser.TryParse(). Throw InvalidOperationException on parse failure.
   - Call ONCE per campaign in CampaignCoordinatorActor. IFluidTemplate is immutable + thread-safe.

2. Render(IFluidTemplate template, ContactSearchDocument contact, Guid campaignId,
          IReadOnlyList<ExtractedLink> links) → string
   - Create TemplateContext, set values:
     {{FirstName}} → contact.FirstName ?? ""
     {{LastName}} → contact.LastName ?? ""
     {{Email}} → contact.Email ?? ""
     {{ContactId}} → contact.Id.ToString()
   - Set link placeholders: {{link_0}}, {{link_1}}, etc.
     Each → "{TrackingBaseUrl}/api/t/c/{link.LinkId}?cid={campaignId}&ctid={contact.Id}"
   - Render template
   - Append open tracking pixel before </body>:
     <img src="{TrackingBaseUrl}/api/t/o/{campaignId}/{contact.Id}" width="1" height="1"
          alt="" style="display:none" />
   - If no </body>, append pixel at end

TrackingBaseUrl: inject via IConfiguration (Aspire service discovery overrides in production).
Fluid auto-encodes HTML by default — do NOT disable it.
```

**Expected output:** `TemplateFieldReplacer.cs` with parse-once/render-many pattern.

- [ ] Done

---

## Step 7 — Implement SmtpEmailSender

**Agent:** `@email-sending-agent`

```
Implement ISmtpEmailSender following implementation-guide.md Step 7.

Place in src/Services/InboxHero.EmailSendingService/Infrastructure/SmtpEmailSender.cs.

- Create SmtpSettings class: Host, Port (default 1025), UseSsl (default false)
- Bind from IOptions<SmtpSettings> (config section "Smtp")
- Method: SendAsync(string fromName, string fromEmail, string toEmail, string subject,
                    string htmlBody, CancellationToken ct)
- Use MailKit SmtpClient: Connect → Send MimeMessage → Disconnect
- Aspire service discovery will override Smtp:Host via the mailpit endpoint binding

Register as transient (new SmtpClient per send for thread safety).
```

**Expected output:** `ISmtpEmailSender`, `SmtpEmailSender`, `SmtpSettings`.

- [ ] Done

---

## Step 8 — Implement TenantCoordinatorActor + CampaignCoordinatorActor

**Agent:** `@email-sending-agent`

```
Implement the 3-level actor hierarchy following implementation-guide.md Steps 10 + actor hierarchy:

Actor hierarchy (see implementation-guide.md — "Actor Hierarchy" section):
  /user/tenant-coordinator (TenantCoordinatorActor)
    ├── {campaign-id-1} (CampaignCoordinatorActor)   ← keyed by CampaignId, NOT TenantId
    ├── {campaign-id-2} (CampaignCoordinatorActor)     (a tenant may run multiple campaigns)
    │     └── email-sender-pool (RoundRobinPool of EmailSenderActors)
    └── ...

1. TenantCoordinatorActor (child-per-entity pattern):
   - Place in src/Services/InboxHero.EmailSendingService/Actors/TenantCoordinatorActor.cs
   - Handles: StartCampaignProcessing, PauseCampaignProcessing, ResumeCampaignProcessing,
     CancelCampaignProcessing
   - GetOrCreateChild CampaignCoordinatorActor keyed by CampaignId (not TenantId)
   - Forward the message to the campaign-specific child
   - Registered in ActorRegistry via registry.Register<TenantCoordinatorActor>()

2. CampaignCoordinatorActor:
   - Place in src/Services/InboxHero.EmailSendingService/Actors/CampaignCoordinatorActor.cs
   - Created as child of TenantCoordinatorActor (one per active campaign)

The coordinator orchestrates the entire campaign send:

1. On StartCampaignProcessing:
   - Read template from Redis via IRedisContactRepository.GetHtmlTemplateAsync(tenantId, campaignId)
   - Parse template ONCE with TemplateFieldReplacer.ParseTemplate()
   - Read links from Redis via GetExtractedLinksAsync(tenantId, campaignId)
   - Read metadata from Redis via GetCampaignMetadataAsync(tenantId, campaignId)
   - Create EmailSenderActor pool as RoundRobinPool (configurable count, default 10)
   - Send ProcessNextBatch to self

2. On ProcessNextBatch:
   - Call IRedisContactRepository.ClaimNextBatchAsync(tenantId, campaignId, batchSize)
     (uses SPOP N on the pending Set — atomic, multi-replica safe)
   - If empty batch → all contacts dispatched; wait for remaining in-flight EmailSendResults
   - For each contact: create SendEmail message (with parsed template, links, metadata)
   - Send to EmailSenderActor pool (round-robin)
   - Schedule next ProcessNextBatch to self

3. On PauseCampaignProcessing:
   - Set a paused flag; stop scheduling ProcessNextBatch
   - Let in-flight sends complete normally (do NOT cancel pending SendEmail messages)

4. On ResumeCampaignProcessing:
   - Clear paused flag; send ProcessNextBatch to self to resume

5. On CancelCampaignProcessing:
   - Stop scheduling ProcessNextBatch
   - Publish CampaignEmailsCompletedEvent (with counts so far)
   - Call IRedisContactRepository.DeleteCampaignCacheAsync(tenantId, campaignId)
   - Stop self

6. On EmailSendResult:
   - Track sent/failed counts
   - When total == (sent + failed):
     Publish CampaignEmailsCompletedEvent(TotalRecipients, EmailsSent, EmailsFailed) to Kafka
     Call IRedisContactRepository.DeleteCampaignCacheAsync(tenantId, campaignId)
     Stop self

Use Context.GetLogger() (not ILogger<T>) per akka-best-practices §9.
Use resolver.Props<EmailSenderActor>() for DI per akka-best-practices §4.
```

**Expected output:** `CampaignCoordinatorActor.cs`

- [ ] Done

---

## Step 9 — Review Supervision Strategy

**Agent:** `@akka-net-specialist`

```
Review the CampaignCoordinatorActor → EmailSenderActor hierarchy.

Context:
- Coordinator creates a pool of EmailSenderActors (configurable, default 10)
- Each sender does: Fluid render (CPU, fast) → MailKit SMTP send (IO, can fail)
- SMTP failures: SmtpCommandException (rejected), SmtpProtocolException (connection),
  TimeoutException, SocketException
- Coordinator tracks sent/failed counts and must complete the campaign

Questions:
1. What SupervisorStrategy for the coordinator over sender pool?
   Proposed: OneForOneStrategy — Resume on SmtpCommandException (transient),
   Restart on SmtpProtocolException/SocketException (connection state corrupted),
   Stop on unknown. Is this correct?
2. Should I wrap the SMTP call in an Akka CircuitBreaker? If yes, what params?
   (maxFailures=5, callTimeout=30s, resetTimeout=60s?)
3. What bounded mailbox size for EmailSenderActors? Target: 100K contacts campaign.
4. Graceful shutdown: should I use CoordinatedShutdown to drain in-flight sends?
5. Actor-scoped CancellationTokenSource cancelled in PostStop() per §10 — correct?
```

**Expected output:** Supervision strategy + mailbox config + circuit breaker decision.

- [ ] Done — strategy applied to CampaignCoordinatorActor

---

## Step 10 — Implement EmailSenderActor

**Agent:** `@email-sending-agent`

```
Implement EmailSenderActor following implementation-guide.md Step 9.

Place in src/Services/InboxHero.EmailSendingService/Actors/EmailSenderActor.cs.

On Receive(SendEmail):
1. Publish EmailInProgressEvent to Kafka (before any work — Analytics tracks attempts)
2. Render HTML: TemplateFieldReplacer.Render(msg.ParsedTemplate, msg.Contact,
   msg.CampaignId, msg.Links)
3. Send email: ISmtpEmailSender.SendAsync(msg.FromName, msg.FromEmail,
   msg.Contact.Email, msg.Subject, renderedHtml, ct)
4. On success:
   - Publish EmailSentEvent to Kafka
   - Reply EmailSendResult(Success=true) to coordinator
5. On SmtpCommandException / SmtpProtocolException / ServiceNotConnectedException:
   - Publish EmailFailedEvent to Kafka
   - Reply EmailSendResult(Success=false, ErrorMessage) to coordinator
6. On OperationCanceledException (actor stopping): graceful exit, no report
7. Unknown exceptions: let propagate to supervision → Restart
8. Use Context.GetLogger() for logging (akka-best-practices §9)
9. Use actor-scoped CancellationTokenSource cancelled in PostStop (§10)

Apply the circuit breaker settings from Step 9 review.
Inject ISmtpEmailSender and KafkaEmailEventPublisher via resolver.Props<T>().
```

**Expected output:** `EmailSenderActor.cs`

- [ ] Done

---

## Step 11 — Implement KafkaEmailEventPublisher

**Agent:** `@email-sending-agent`

```
Implement KafkaEmailEventPublisher following implementation-guide.md Step 5.

Place in src/Services/InboxHero.EmailSendingService/Infrastructure/KafkaEmailEventPublisher.cs.

Methods:
- PublishEmailSentAsync(EmailSentEvent)
- PublishEmailFailedAsync(EmailFailedEvent)
- PublishCampaignCompletedAsync(CampaignEmailsCompletedEvent)

Use IProducer<string, string> from Aspire Kafka integration.
Publish to TopicNames.EmailEvents topic.
Key: CampaignId.ToString() (for partition locality).
Value: JSON-serialized event.
Register as singleton.
```

**Expected output:** `KafkaEmailEventPublisher.cs`

- [ ] Done

---

## Step 12 — Wire Kafka Consumer (MediatR Handler)

**Agent:** `@email-sending-agent`

```
Implement the MediatR handler that bridges Kafka → Akka following implementation-guide.md Step 11.

Place in src/Services/InboxHero.EmailSendingService/EventHandlers/CampaignStartedDomainEventHandler.cs.

This handler receives CampaignStartedDomainEvent (deserialized by KafkaEventsHandler from
OutboxEnvelope) and creates/messages the coordinator actor.

Important: CampaignStartedDomainEvent is defined in InboxHero.CampaignService.Domain
but it's a shared contract published to Kafka. The EmailSendingService needs its own
copy or a reference to the shared contracts project. Check how AnalyticsService does it
(see src/Services/InboxHero.AnalyticsService/Program.cs — it registers a
OutboxEventTypeResolver that maps the event type string).

The handler should:
1. Inject IRequiredActor<TenantCoordinatorActor> (from Akka.Hosting actor registry)
2. Get the ActorRef: tenantCoordinatorAccessor.ActorRef
3. Tell StartCampaignProcessing(request.Id, request.TenantId)
   The TenantCoordinatorActor will create/lookup the CampaignCoordinatorActor child.
   The coordinator reads Redis using (tenantId, campaignId) — it does NOT need the
   cache keys from the event because RedisContactRepository reconstructs them internally.

Follow the AnalyticsService pattern for consuming cross-service domain events.
Note: CampaignStartedDomainEvent is in InboxHero.CampaignService.Domain — add a
project reference to CampaignService or create a shared copy in Shared.Contracts.
```

**Expected output:** `CampaignStartedDomainEventHandler.cs` + event type registration in Program.cs.

- [ ] Done

---

## Step 13 — Update CampaignService Completion Loop

**Agent:** `@backend-engineering-agent`

`
Wire CampaignService to receive the CampaignEmailsCompletedEvent and mark campaigns as complete.

Context:
- CampaignEmailsCompletedEvent is published by EmailSendingService to TopicNames.EmailEvents
- Campaign.Complete() exists in CampaignService.Domain but is never called today
- Campaign.TotalRecipients / EmailsSent / EmailsFailed fields exist but are never populated

Changes needed:

1. Move CampaignEmailsCompletedEvent to InboxHero.Shared.Contracts.Campaigns/
   (it must be consumable by CampaignService without a project reference to EmailSendingService)

2. src/Services/InboxHero.CampaignService/Program.cs:
   - Register a second KafkaEventsHandler for TopicNames.EmailEvents
     (follow the keyed consumer pattern: consumer group "campaign-email-events-consumer")
   - Register CampaignEmailsCompletedEvent in OutboxEventTypeResolver

3. Create src/Services/InboxHero.CampaignService/EventHandlers/CampaignEmailsCompletedEventHandler.cs:
   - IRequestHandler<CampaignEmailsCompletedEvent>
   - Load campaign from repository by CampaignId
   - Call campaign.SetStats(event.TotalRecipients, event.EmailsSent, event.EmailsFailed)
     (add SetStats to Campaign domain model if it doesn't exist)
   - Call campaign.Complete() → emits CampaignCompletedDomainEvent with real stats
   - Save campaign

4. Update Campaign.Complete() to pass real stats into CampaignCompletedDomainEvent
   (currently emits TotalRecipients=0, EmailsSent=0, EmailsFailed=0)

Follow the existing CampaignStartedDomainEventHandler pattern for loading/saving the aggregate.
`

**Expected output:** CampaignEmailsCompletedEventHandler + second KafkaEventsHandler in CampaignService.

- [ ] Done

---

## Step 14 — Update AnalyticsService Email Event Consumers

**Agent:** `@analytics-agent`

`
Wire AnalyticsService to consume email-events and record per-contact delivery outcomes.

Context:
- AnalyticsService currently subscribes to analytics-events and campaigns-events only
- AnalyticsEventType.EmailSent and EmailFailed exist but are never recorded
- EmailSendingService publishes to TopicNames.EmailEvents: EmailInProgressEvent,
  EmailSentEvent, EmailFailedEvent, CampaignEmailsCompletedEvent

Changes needed:

1. src/Services/InboxHero.AnalyticsService/Program.cs:
   - Register a third KafkaEventsHandler for TopicNames.EmailEvents
     (consumer group "analytics-email-events-consumer" — keyed, following existing pattern)
   - Register EmailSentEvent, EmailFailedEvent, CampaignEmailsCompletedEvent
     in OutboxEventTypeResolver

2. Create event handlers:
   - EmailSentEventHandler: record AnalyticsEvent(Type=EmailSent, CampaignId, ContactId, Timestamp)
   - EmailFailedEventHandler: record AnalyticsEvent(Type=EmailFailed, CampaignId, ContactId, Reason, Timestamp)

3. CampaignEmailsCompletedEvent (optional here if CampaignService already handles stats):
   - Update the campaign analytics summary (EmailsSent, EmailsFailed totals)
   - Or rely on individual EmailSent/EmailFailed events already recorded in step 2

Follow the existing CampaignStartedDomainEventHandler pattern in AnalyticsService
(see src/Services/InboxHero.AnalyticsService/EventHandlers/).
`

**Expected output:** Two new event handlers in AnalyticsService + third KafkaEventsHandler registration.

- [ ] Done

---

## Step 15 — Security Review

**Agent:** `@security-agent`

```
Review the EmailSendingService for security concerns:

1. Fluid template rendering — Fluid auto-encodes HTML by default. Is this sufficient
   to prevent XSS? Could a malicious template bypass encoding? Review TemplateFieldReplacer.
2. SMTP credentials — are they sourced from Aspire config only (not hardcoded)?
   Check SmtpSettings binding.
3. Redis cache keys — the keys come from CampaignStartedDomainEvent. Could a malicious
   event inject a key that reads another tenant's data? Review key validation.
4. Open tracking pixel URL — the URL contains campaignId and contactId (GUIDs). Is this
   sufficient to prevent PII leakage? Should it use HMAC signing like the click tracker?
5. Dead letter topic (email-dead-letter) — does it contain email addresses or other PII?
   Should we redact before publishing?
6. Kafka payloads — do EmailSentEvent/EmailFailedEvent contain unnecessary PII?
```

**Expected output:** Security findings + recommended fixes.

- [ ] Done — all findings addressed

---

## Step 16 — Performance Tuning

**Agent:** `@performance-optimization-agent`

```
Review EmailSendingService performance for a target of 100K contacts per campaign:

1. EmailSenderActor pool size — how many workers? Consider: SMTP is IO-bound (~50ms per
   send to Mailpit), Fluid render is CPU-bound (~0.1ms per contact).
2. Redis ClaimNextBatchAsync batch size — currently uses HGETALL + filter. For 100K contacts,
   this scans the entire hash. Should we use a cursor-based approach or a sorted set?
3. IFluidTemplate parse-once pattern — parsed in coordinator, passed in SendEmail message.
   IFluidTemplate is immutable + thread-safe. Confirm no GC pressure from message copies.
4. Bounded mailbox size for EmailSenderActor — what's the right number to balance
   throughput vs. memory?
5. Kafka producer batching — what LingerMs and BatchSize for the email-events producer?
6. SMTP connection pooling — should EmailSenderActor reuse SmtpClient connections or
   create-per-send?
```

**Expected output:** Concrete tuning recommendations with numbers.

- [ ] Done — config values applied

---

## Step 17 — Write Tests

**Agent:** `@testing-agent`

```
Write tests for the EmailSendingService following existing patterns
(xUnit + NSubstitute, see src/Tests/).

Unit tests:
1. TemplateFieldReplacer.ParseTemplate — valid HTML returns IFluidTemplate
2. TemplateFieldReplacer.ParseTemplate — invalid Fluid syntax throws InvalidOperationException
3. TemplateFieldReplacer.Render — merge fields {{FirstName}}, {{LastName}}, {{Email}} replaced
4. TemplateFieldReplacer.Render — link placeholders {{link_0}}, {{link_1}} replaced with tracking URLs
5. TemplateFieldReplacer.Render — open tracking pixel injected before </body>
6. TemplateFieldReplacer.Render — pixel appended when no </body> tag exists
7. TemplateFieldReplacer.Render — HTML encoding: FirstName with <script> is escaped
8. RedisContactRepository.ClaimNextBatchAsync — returns only NotProcessed contacts
9. SmtpEmailSender — sends MimeMessage with correct From/To/Subject/HtmlBody
10. KafkaEmailEventPublisher — publishes to correct topic with campaignId as key

Integration test (Aspire fixture with real containers):
11. CampaignStartedDomainEvent → Kafka campaigns-events → EmailSendingService consumes
    → sends emails → Mailpit receives them → email-events Kafka topic has EmailSentEvents

Place unit tests in src/Tests/InboxHero.EmailSendingService.Tests/
Place integration tests in src/Tests/InboxHero.EmailSendingService.IntegrationTests/
```

**Expected output:** Test projects + test files.

- [ ] Done — all tests pass

---

## Step 18 — Configuration

**Agent:** `@email-sending-agent`

```
Create appsettings.json for the EmailSendingService following implementation-guide.md 'Configuration' section.

Sections needed:
- Smtp: { Host: "localhost", Port: 1025, EnableSsl: false }
  (Aspire service discovery overrides Host via mailpit endpoint binding)
- CampaignProcessing: { BatchSize: 50, WorkerCount: 10 }
- AkkaSettings: { ActorSystemName: "EmailSendingSystem", ExecutionMode: "LocalTest" }
  (Step 18 adds Clustered mode)

Also add configuration binding in Program.cs:
  builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("Smtp"));
Use the ConfigureEmailSendingAkka extension from the guide Step 16.4 instead of
inline AddAkka.
```

**Expected output:** `appsettings.json` + settings binding in `Program.cs`.

- [ ] Done

---

## Step 19 — Final Validation (Local Mode)

Run these commands to verify everything works:

```bash
# 1. Build everything
dotnet build

# 2. Run all tests
dotnet test

# 3. Start Aspire
dotnet run --project src/Aspire/InboxHero.AppHost
```

**Verify in Aspire dashboard** (`https://localhost:17208`):

- [ ] Mailpit container is running (status: Running)
- [ ] EmailSendingService is healthy (status: Running)
- [ ] Kafka topics exist: `email-events`, `email-events-dlq`, `email-dead-letter`
- [ ] EmailSendingService shows connections to: kafka, redis, mailpit

**Verify Mailpit UI** at `http://localhost:8025`:

- [ ] UI is accessible (should show empty inbox)

**End-to-end test** (manual):

1. Create a campaign via API (POST /api/campaigns)
2. Schedule + start the campaign
3. Watch CampaignService logs: should show Redis caching activity
4. Watch EmailSendingService logs: should show Kafka consumption + email sends
5. Check Mailpit UI: sent emails should appear with correct subject, from, to, HTML
6. Check emails contain **tracking redirect URLs** (not original URLs) in `<a href>` tags
7. Check emails contain a **tracking pixel** `<img>` tag before `</body>`
8. Check Kafka `email-events` topic: should have `EmailInProgressEvent`, `EmailSentEvent` messages
9. Check Kafka `email-events` topic: should have `CampaignEmailsCompletedEvent` at the end

- [ ] All manual checks pass

---

## Step 20 — Horizontal Scaling with Akka.Cluster (Optional)

> Only needed for production multi-replica deployment. Skip for local development.

**Agent:** `@akka-net-specialist`

```
Implement horizontal scaling following implementation-guide.md Step 16.

The EmailSendingService can run N replicas, each with its own coordinator + sender pool.
Redis atomic claiming (ClaimNextBatchAsync) already prevents duplicate sends.

1. Add NuGet packages to Directory.Packages.props + csproj (guide Step 16.1):
   - Akka.Cluster.Hosting, Akka.Management, Akka.Management.Cluster.Bootstrap
   - Akka.Discovery.Azure (for Azure Table Storage discovery)
   - Akka.Discovery.Config.Hosting (for local/test config discovery)

2. Create Config/AkkaSettings.cs (guide Step 16.2):
   - AkkaExecutionMode enum: LocalTest | Clustered
   - AkkaSettings: ActorSystemName, ExecutionMode, RemoteOptions, ClusterOptions
   - AkkaManagementOptions: Enabled, Hostname, Port, ServiceName, DiscoveryMethod

3. Create Config/AkkaConfiguration.cs (guide Step 16.3):
   - ConfigureEmailSendingAkka() extension method
   - ConfigureNetwork() — LocalTest = no remoting, Clustered = full cluster setup
   - ConfigureDiscovery() — Config, Kubernetes, or AzureTableStorage modes

4. Create AkkaManagementExtensions.cs in AppHost (guide Step 16.5):
   - .ConfigureAkkaCluster(azureStorage, replicas) extension
   - Wires WithReplicas(N), Azure Table discovery, management endpoints

5. Update Program.cs to use builder.Services.ConfigureEmailSendingAkka(builder.Configuration)
   instead of inline AddAkka block (guide Step 16.4)
```

**Expected output:** Cluster-ready configuration, toggleable via `AkkaSettings:ExecutionMode`.

- [ ] Done

---

## Troubleshooting

| Problem | Agent to ask | Likely cause |
|---|---|---|
| EmailSendingService doesn't consume events | `@email-sending-agent` | OutboxEventTypeResolver doesn't have CampaignStartedDomainEvent registered |
| Fluid template parse fails | `@email-sending-agent` | HTML has unclosed `{{ }}` — check HtmlLinkExtractor output |
| SMTP connection refused | `@devops-agent` | Mailpit not started or wrong port — check AppHost Mailpit config |
| Redis returns null for template | `@data-engineering-agent` | CampaignStartingDomainEventHandler failed — check CampaignService logs |
| Actors crash repeatedly | `@akka-net-specialist` | Supervision strategy misconfigured — check exception types |
| Campaign stays Running after emails sent | `@backend-engineering-agent` | CampaignService not consuming email-events — see Step 13 |
| Emails sent but Analytics shows no records | `@analytics-agent` | AnalyticsService not consuming email-events — see Step 14 |
| Race condition in contact claiming | `@dotnet-concurrency-specialist` | ClaimNextBatchAsync: verify SPOP is used, not HGETALL+filter |
| Emails not in Mailpit | `@email-sending-agent` | Check SmtpEmailSender — is it connecting to the right host:port? |
| Kafka producer errors | `@devops-agent` | Topic doesn't exist — check EnsureTopicExists in AppHost |

- [ ] Build succeeds
- [ ] All services start in Aspire
- [ ] Mailpit UI accessible
- [ ] All tests pass
