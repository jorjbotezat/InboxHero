# History — Architect

> Learnings and context accumulated from working on InboxHero.

*No history recorded yet. This file will be updated as the agent works on the project.*

## Learnings

### 2026-04-16: Keycloak Auth Wiring Review (PR: auth wiring for all services)

**Context:** Reviewed Keycloak auth wiring extension methods, ClaimsTransformation, 5 newly-secured services, Cosmos DB TTL change, and realm export changes.

**Key findings:**

1. **`MapDefaultEndpoints()` does NOT call `UseTenantContext()`** — the decisions.md decision "UseTenantContext is in MapDefaultEndpoints" was aspirational but never implemented in the actual `Extensions.cs`. Each service calls it explicitly before `MapDefaultEndpoints()`. This is correct and working but contradicts decisions.md. Internal-only services (EngagementProjectionService, EmailSendingService) intentionally omit it.

2. **`AddTenantContext()` is called 3 times per service**: once in `AddServiceDefaults()`, once in `AddInboxHeroAuth()`, and once explicitly in each service `Program.cs`. Safe due to `TryAddScoped`, but the explicit call is redundant and should be removed from service Program.cs files.

3. **Cosmos DB TTL is a split concern**: The `OutboxMessageEntityCosmosDbTypeConfiguration` is used by EF Core to create Cosmos containers. `HasDefaultTimeToLive(-1)` sets the container to support per-document TTL. `builder.Ignore(c => c.TimeToLive)` prevents EF Core from writing the `ttl` field. **Both settings can and should coexist.** The `InboxHero.AzureFunctions.OutboxPublisher` writes `_ttl` to processed outbox documents via its own `OutboxMessageDocument` model (using Cosmos SDK directly). For Cosmos to honor those `_ttl` values, the container needs `defaultTimeToLive = -1`. Removing `HasDefaultTimeToLive(-1)` without restoring it causes TTL to silently fail in fresh environments.

4. **`KeycloakRolesClaimsTransformation` creates a single-identity `ClaimsPrincipal`** — uses `new ClaimsPrincipal(clonedIdentity)` which only carries the primary identity. If the JWT middleware ever produces multi-identity principals (e.g., combined auth schemes), secondary identities are dropped. Not a practical issue today.

5. **`WithKeycloakAuth()` correctly uses the `http` endpoint** for injecting `Keycloak__auth-server-url` — this allows `AddKeycloakWebApiAuthentication` to use the correct runtime URL, and `RequireHttpsMetadata = false` in dev prevents the JWT middleware from crashing on HTTP Keycloak.

6. **`inboxhero-api-audience` protocol mapper is critical** — without it, `aud` claim doesn't include `inboxhero-api`, causing JWT Bearer validation to reject all tokens from the SPA.

7. **Services previously without Keycloak wiring were not functionally unprotected in dev** — they fell back to `http://localhost:18080` in appsettings.json, which worked locally. But the fix is correct for containerized and production deployments.

8. **`EngagementProjectionService` and `EmailSendingService` correctly omit Keycloak wiring** — they are internal event-processing services without user-facing authenticated endpoints.

### 2026-04-18: C# EditorConfig Enforcement Review

**Context:** Reviewed `.editorconfig` against `Directory.Build.props` for build-time C# enforcement.

**Key findings:**

1. **`IDE0005` must stay out of build while `GenerateDocumentationFile=false`** — with `TreatWarningsAsErrors=true` and `EnforceCodeStyleInBuild=true`, enabling `IDE0005` causes Roslyn build failures before normal C# analysis. If the repo keeps XML documentation file generation off, `.editorconfig` must set `dotnet_diagnostic.IDE0005.severity = none`.

2. **Static private/internal field naming is not standardized enough to enforce** — sampled source files in `src\Shared\InboxHero.Shared\`, `src\Services\InboxHero.AnalyticsService\`, and related services use both PascalCase and `_camelCase` static fields, with no meaningful `s_` convention. A dedicated static-field rule therefore creates architectural noise instead of a stable contract; keep it disabled until the codebase converges on a single convention.

3. **Relevant control points are centralized** — C# build enforcement comes from `Directory.Build.props`, while analyzer behavior is driven from the repo-root `.editorconfig`. Future style changes should be validated against both files together, not in isolation.

### 2026-04-18: Private Static Field Naming Preference

**Context:** Updated `.editorconfig` after the user rejected the `s_` prefix for private/internal static fields.

**Key findings:**

1. **The clean Roslyn-compatible approach is an explicit opt-out rule, not a replacement prefix** — keep the broader `_camelCase` rule for private/internal fields, and add a more specific private/internal static-field rule with `severity = none` so static members are excluded from enforced renames.

2. **The source tree still mixes static naming styles** — examples include PascalCase static fields in `src\Shared\InboxHero.Shared\Kafka\KafkaEventsHandler.cs` and underscore-prefixed static fields in `src\Shared\InboxHero.Shared\TenantContext\TenantMiddleware.cs`. Until that converges, architecture should prefer “no enforced static convention” over a synthetic `s_` standard.

### 2026-04-18: EditorConfig Resolution Completed
 
 📌 **Team update (2026-04-18T20:42:40Z):** .editorconfig has been refactored to remove the s_ prefix rule for static fields. Private/internal field naming is now consolidated under _camelCase for both static and non-static fields. CA1018–CA2245 and IDE0011–IDE2000 analyzer diagnostics have been added. Change validated against InboxHero.Shared. Branch: chore/editorconfig-rules. Status: Ready for merge. Note: Pre-existing MailKit vulnerability prevents full solution restore (out of scope).

### 2026-04-18: Migrations Folder Analyzer Opt-Out

**Context:** Updated the repo-root `.editorconfig` so EF Core migration source files are treated as generated code without weakening rules for hand-written C#.

**Key findings:**

1. **The clean folder-scoped override is a trailing EditorConfig section** — adding `[**/Migrations/**.cs]` after the main `[*.cs]` rules keeps precedence explicit and limits the exemption to directories literally named `Migrations`.

2. **`generated_code = true` is the right abstraction for migration artifacts** — it tells Roslyn analyzers to treat migration files as generated instead of scattering per-diagnostic `severity = none` overrides that would be harder to govern long term.

3. **Relevant control path is centralized at the repo root** — this repo’s migration folders currently live under service infrastructure paths such as `src\Services\InboxHero.AnalyticsService\Infrastructure\Migrations\` and `src\Services\InboxHero.TenantManagementService\Infrastructure\Migrations\`, so one root override covers every service consistently.

📌 **Team update (2026-04-18T18:58:02Z):** EditorConfig updated to treat migration files as generated code. Decision merged to decisions.md with supporting rationale on build-time enforcement and static-field naming. All Architect decisions in inbox merged and deleted. Orchestration log and session log created. Status: Ready for validation and merge.

### 2026-04-18: Architecture Review of chore/editorconfig-rules Branch

**Context:** Full architecture review of ~90 changed files. Branch enforces `.editorconfig` brace rules, removes redundant defaults, and includes one significant gateway auth refactor.

**Key findings:**

1. **Gateway auth moved from global to per-route** — `app.MapReverseProxy().RequireAuthorization()` replaced with per-route `AuthorizationPolicy` in `appsettings.json`. All 13 routes verified to have explicit policies (`Default` or `Anonymous`). `images-route` correctly uses `Anonymous` for email editor/rendered content. No unprotected routes found. This is a cleaner pattern.

2. **Campaign.Schedule had misleading indentation** — `if (scheduledAt <= DateTime.UtcNow)` was indented as if inside the preceding `if` block but was actually at method scope. The brace refactor corrected this without changing behavior — a genuine code quality fix.

3. **`ServiceDescriptor.Singleton` type inference in KafkaEventsHandlerExtensions** — second overload dropped explicit `<IHostedService>` type parameter, relying on return-type inference from `(IHostedService)` cast. Behaviorally identical; first overload (line 24) retains explicit type.

4. **`_settings.Password!` null-forgiving in EmailSenderActor** — safe because `SmtpSettingsValidator` enforces Username/Password as a pair. Guard `!string.IsNullOrWhiteSpace(Username)` guarantees Password is also populated at runtime.

5. **Domain model changes are purely cosmetic** — `Campaign.cs`, `Invitation.cs`, `EmailTemplate.cs`, `CampaignLink.cs` only add braces and fix whitespace. No invariant changes. `EmailTemplate.SetName` replaced FQN with `nameof(Name)` — same behavior.

6. **Shared kernel `ValueObject.cs` and `ValueObjectJsonConverterFactory.cs`** — brace-only changes, no behavioral impact on equality or serialization.

7. **Outbox pattern intact** — `OutboxMessage.Processed` removed redundant `= false` default (bool defaults to false). Outbox processors and event resolver changes are brace-only.

8. **Akka.NET actors** — `CampaignCoordinatorActor` and `EmailSenderActor` changes are brace-only. No message passing, lifecycle, or backpressure logic altered.

9. **`IEndpoint.cs` and `RegisterEndpointExtensions.cs`** — removed file-scoped `using` directives (covered by GlobalUsings). No API surface change.

**Verdict:** ⚠️ APPROVED WITH NOTES — gateway auth refactor is correct and all routes are covered.

### 2026-04-19: Architecture Review — Contact Custom Properties Feature

**Context:** Post-implementation review of the Contact Custom Properties feature. Feature is complete and all tests pass.

**What was reviewed:**
- `ContactSchema` aggregate (`ContactSchema.cs`, `FieldDefinition.cs`)
- `ContactSchemaEntityTypeConfiguration.cs` (HasConversion + STJ workaround)
- Schema command/query handlers and endpoints (`Features/Contacts/Schema/`)
- Domain event definitions and handlers (`Events/`, `EventHandlers/`)
- `CreateContactCommand.cs` — cross-aggregate schema validation
- `ContactSearchDocument.cs` (shared contract extension)
- `ContactEventIndex.cs` (ES mapping for CustomFields)
- `Program.cs` — OutboxEventTypeResolver registration
- `PublishContactsEvents.cs` Azure Function (change feed → Kafka relay)
- `KafkaEventsHandler.cs` (generic Kafka consumer loop)

**Verdict: APPROVED WITH CONDITIONS**

**Key findings:**

1. **Dead domain event handlers** — `ContactSchemaCreatedDomainEventHandler` and `ContactSchemaUpdatedDomainEventHandler` are NEVER dispatched. The `OutboxEventTypeResolver` in `Program.cs` registers only `ContactCreated/Updated/Deleted` events. Schema event types are omitted. The Kafka consumer loop skips them with a debug log. Handlers exist but are unreachable. Two paths: (a) register schema types + give handlers real work (e.g., schema cache invalidation), or (b) remove handlers if no reaction is needed. Currently they only log.

2. **Schema events ride `contact-events` topic** — `OutboxMessage` entities use the default Cosmos container ("Contacts"). `PublishContactsEvents` Azure Function monitors "Contacts" change feed → publishes ALL outbox messages to `contact-events`. Schema events pollute this topic. Downstream consumers skip them gracefully via the type resolver, but the topic's semantic contract is violated. Options: add a dedicated `contact-schema-events` topic with its own Azure Function trigger on "ContactSchemas" container, or formally accept co-mingling on `contact-events`.

3. **`ResourceNames.CosmosContainer` missing `ContactSchemas` constant** — container name "ContactSchemas" is hardcoded in `ContactSchemaEntityTypeConfiguration.cs`. Should be a shared constant in `ResourceNames.CosmosContainer`.

4. **Cross-aggregate read in command handler** — `CreateContactCommand` and `UpdateContactCommand` read `ContactSchemas` within a Contact mutation command. Architecturally tolerable (read-only, same service), but creates implicit coupling and adds a Cosmos DB round-trip per contact write. Problematic for bulk import scenarios.

5. **No DELETE endpoint / orphan field cleanup** — when fields are dropped from the schema via PUT, contacts retain orphaned key/value pairs. Acceptable for current phase but needs a data-migration story before GA.

6. **No functional blockers** — Outbox pattern is intact (PublishDomainEventInterceptor writes domain events to Outbox correctly). Schema persists correctly. Downstream consumers handle unknown event types gracefully.

### 2026-06-01: EventCatalog Design — Full Event Inventory

**Context:** Designed the EventCatalog integration for InboxHero. Scanned all 8 services,
shared contracts, AppHost, and Azure Functions to produce a complete event inventory.

**Key findings:**

1. **6 Kafka topics confirmed:** `contact-events`, `segment-events`, `template-events`,
   `campaigns-events`, `analytics-events`, `email-events` — each with DLQ. `email-events`
   additionally has `email-dead-letter` for permanent failures.

2. **22 distinct domain events/messages catalogued** across all topics.

3. **Two dead-letter events identified:** `ContactSchemaCreated` and `ContactSchemaUpdated`
   are produced to `contact-events` via the Cosmos Outbox but no service has registered
   them in `OutboxEventTypeResolver` and no active MediatR handler exists. They are silently
   skipped by all consumers.

4. **`template-events` has no consumers.** EmailTemplateService produces 5 event types to
   this topic but nothing consumes them. The topic and consumer group exist but
   `OutboxEventTypeResolver` is empty for this service.

5. **Two sanctioned Outbox bypasses:** `CampaignService.AzureFunctions` publishes
   `CampaignStarting` directly to Kafka (timer trigger, no transactional state).
   `EmailSendingService` publishes `EmailSent/EmailFailed/CampaignEmailsCompleted` directly
   via `KafkaEmailEventPublisher` (actor system, high-throughput batch publishing).

6. **`AnalyticsEventIngested` is a self-loop:** AnalyticsService both produces and consumes
   this event on `analytics-events`. The self-consumption uses `ON CONFLICT DO NOTHING`
   for idempotency against Kafka redelivery.

7. **`EngagementProjectionService` uses a dedicated consumer group** (`engagement-projection-analytics-events`)
   on `analytics-events`, separate from AnalyticsService's `analytics-events-consumer`.
   It filters only `EmailOpened` and `LinkClicked` event types.

8. **`InteractionProcessorService` is a ghost service:** The folder `src/Services/InboxHero.InteractionProcessorService`
   exists but contains only `bin/obj` directories — no source code. It is either planned
   or abandoned.

9. **`TenantManagementService` has no Kafka integration:** `TenantCreatedDomainEvent` exists
   in the domain but is not wired to any Outbox or Kafka topic.

**Catalog structure decision:**
- `docs/eventcatalog/` with `domains/`, `services/`, `events/`, `channels/`
- 4 bounded context domains: ContactManagement, EmailDelivery, Analytics, Platform
- 10 services catalogued (including both AzureFunctions apps)
- 22 event MDX stubs + 6 channel MDX files + 4 domain MDX files created
- `eventcatalog.config.js` and `CATALOG_PLAN.md` written as DevOps agent handoff artifacts

### 2026-04-19: README Architecture Audit and Documentation Update

**Context:** Reviewed `README.md` against current codebase to verify accuracy of service list, tech stack, architecture patterns, and infrastructure descriptions.

**Key findings:**

1. **Missing EngagementProjectionService** — The service existed in the codebase (`src/Services/InboxHero.EngagementProjectionService`) but was completely absent from README. This is an internal event-projection service (Port 5112/5113) that consumes Analytics events from Kafka and projects them into Elasticsearch for behavioral segmentation. It has no user-facing API and should not be documented in API routes.

2. **Inconsistent service port documentation** — README listed only HTTP ports (5100, 5102, etc.) but the AppHost (`src/Aspire/InboxHero.AppHost/Program.cs`) explicitly configures HTTPS ports for all services. Updated all service entries to show both HTTP and HTTPS ports (e.g., "Port 5100 (HTTP) / 5101 (HTTPS)").

3. **TenantManagementService port was wrong** — README claimed it was on port 5115, but AppHost shows it uses 5114 HTTP and 5115 HTTPS. This was a simple documentation bug, not an actual port misconfiguration.

4. **API Gateway was not listed first in services** — The README services section began with Contact Management API, not the API Gateway. Reordered to place API Gateway (5000/5001) at the top for clarity — it's the entry point all traffic flows through.

5. **Platform admin tenant selector feature documented** — TenantManagementService description now mentions it "Provides a tenant selector UI for `PlatformAdmin` users to operate across tenants" — this feature allows global admins to switch between tenants.

6. **Architecture diagram had orphaned text** — Lines showing "TenantManagementService (Port 5115)" with sub-bullets were floating outside the ASCII diagram box, suggesting they were once part of a more complex diagram. Removed them since the service is now properly described in the Services section.

7. **Analytics Service description strengthened** — Changed "aggregates them into campaign summaries" to "aggregates them into campaign summaries **via the Outbox Pattern**" to make the event-driven contract explicit.

8. **Email Sending Service description updated** — Changed "Akka.NET + Redis + Mailpit (dev)" to "Akka.NET + Redis + SMTP" — Mailpit is a dev-only dependency not central to the service's architecture. Updated to reflect the actual protocol used.

**Verdict:** ✅ README is now accurate and complete. All 9 services (API Gateway + 8 microservices) documented with correct ports, HTTPS support, and architectural roles. No broken links or outdated references found in the rest of the README.

**Branch:** Updated on feature/platform-admin-tenant-selector (commit c7362c4)

📌 Team update (2026-06-02 00:00:00 UTC): Automation Journeys + EventCatalog design finalized — multiple blocking decisions resolved across domain, data, backend, devops, and testing layers
