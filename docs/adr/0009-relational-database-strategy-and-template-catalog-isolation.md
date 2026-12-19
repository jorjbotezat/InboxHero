# ADR 0009: Dual Relational Database Strategy, Template Catalog Isolation & Hardened Thumbnail Generation

- **Status:** Accepted
- **Date:** 2026-12-18
- **Issue:** [#131](https://github.com/jorjbotezat/InboxHero/issues/131)
- **Services Affected:** `InboxHero.AppHost`, `InboxHero.Shared.Aspire`, `InboxHero.EmailTemplateService`, `InboxHero.TemplateCatalogService`, `InboxHero.CampaignService`, `InboxHero.TenantManagementService`, `InboxHero.AnalyticsService`

---

## 1. Context & Problem Statement

As InboxHero's relational footprint and template capabilities matured after [ADR 0002](0002-polyglot-persistence-and-transactional-outbox-kafka.md), three concrete architectural questions and operational risks needed explicit resolution:

1. **Dual Relational Engines (SQL Server + PostgreSQL 17):** InboxHero runs both SQL Server (`CampaignService`, `EmailTemplateService`, `TenantManagementService`) and PostgreSQL 17 (`AnalyticsService`, `TemplateCatalogService`, plus `pgvector` in `ContactManagementApi` and `SegmentationService`). Without an explicit boundary decision, contributors risk treating the dual setup as accidental sprawl—or prematurely migrating everything onto one engine at the cost of losing SQL Server's `UPDLOCK, ROWLOCK, READPAST` claiming and planned Temporal Tables (`#149`/`#150`), or losing PostgreSQL's `pgvector` HNSW indexes and `REFRESH MATERIALIZED VIEW CONCURRENTLY`.
2. **Shared Blob Connection String Between Tenant & Catalog Templates:** `TemplateCatalogService` (a global, non-tenant resource) previously bound `ResourceNames.TemplateStorage` (`inboxHero-template-storage`) alongside `EmailTemplateService` (a strictly tenant-scoped service), and both services constructed `new BlobServiceClient(...)` manually instead of using Aspire's `AddAzureBlobServiceClient(...)` integration. Sharing a storage connection string blurs tenant/global isolation boundaries and blocks independent RBAC, lifecycle, and quota policies.
3. **Playwright Thumbnail Self-Consumption & SSRF / Runtime Install Risks:** `EmailTemplateService` previously triggered thumbnail generation by producing `EmailTemplateContentUpdatedDomainEvent` to Kafka `template-events` and consuming it back in the same service via `KafkaEventsHandler` -> `EmailTemplateContentUpdatedDomainEventHandler`. Inside `PlaywrightTemplateThumbnailGenerator`, Chromium was auto-installed at runtime via `Microsoft.Playwright.Program.Main(["install", "chromium"])` behind a static `SemaphoreSlim`, and arbitrary external/internal subresource URLs inside user-supplied HTML were not intercepted or blocked against SSRF.

---

## 2. Decision & Architecture

We formalize three complementary decisions:

### A. Intentional Dual Relational Strategy (SQL Server + PostgreSQL 17)

Each relational engine is retained for distinct workload strengths rather than consolidated prematurely:

- **SQL Server (`CampaignService`, `EmailTemplateService`, `TenantManagementService`):**
  - Owns transactional state-machine workflows (`Campaigns`, `EmailTemplates`, `Tenants`, `Invitations`, `TenantMemberships`).
  - Uses pessimistic row-level queue claiming via `WITH (UPDLOCK, ROWLOCK, READPAST)` in both [`SqlOutboxProcessor.cs`](../../src/Shared/InboxHero.Shared/Outbox/SqlOutboxProcessor.cs) and [`ScheduledCampaignTriggerWorker.cs`](../../src/Services/InboxHero.CampaignService/Infrastructure/Workers/ScheduledCampaignTriggerWorker.cs) so multiple replicas never claim the same outbox rows or due campaigns.
  - Supports native **SQL Server System-Versioned Temporal Tables** (tracked in issues `#149` and `#150`) for immutable point-in-time audit history on campaigns and templates without application-level trigger boilerplate.
- **PostgreSQL 17 (`pgvector/pgvector:pg17` — `AnalyticsService`, `TemplateCatalogService`, `ContactManagementApi`, `SegmentationService`):**
  - Powers analytical materialized views (`mv_campaign_summaries`, `mv_campaign_link_summaries`) with advisory-lock concurrency coordination, `COPY` binary ingestion, and 768-dimensional `pgvector` HNSW cosine similarity indexes (`CsvColumnVectorDbContext`, `CampaignSnapshot` embeddings).
  - Hosts global, non-tenant `CatalogTemplates` (`TemplateCatalogDbContext`) with normalized unique `Slug` indexing and shares [`NpgsqlOutboxProcessor.cs`](../../src/Shared/InboxHero.Shared/Outbox/NpgsqlOutboxProcessor.cs) (`FOR UPDATE SKIP LOCKED`) in `InboxHero.Shared`.

### B. Isolated `TemplateCatalogService` Marketplace Boundary

`TemplateCatalogService` operates as a strictly isolated global starter-template boundary with zero shared databases or storage accounts with tenant workspaces:

```mermaid
flowchart LR
    subgraph GlobalCatalog["Global Marketplace Boundary (PlatformAdmin / Global Read)"]
        CatalogSvc["InboxHero.TemplateCatalogService"]
        CatalogPg[("PostgreSQL: TemplateCatalogDb")]
        CatalogBlob[("Azure Blob: inboxHero-template-catalog-storage\n(container: template-catalog)")]
        CatalogSvc --> CatalogPg
        CatalogSvc --> CatalogBlob
    end

    subgraph TenantWorkspace["Tenant Boundary (X-Tenant-Id Scoped)"]
        Web["InboxHero.Web (useTemplate Copy-on-Clone)"]
        TemplateSvc["InboxHero.EmailTemplateService"]
        TemplateSql[("SQL Server: EmailTemplateDb")]
        TemplateBlob[("Azure Blob: inboxHero-template-storage\n(container: email-templates)")]
        TemplateSvc --> TemplateSql
        TemplateSvc --> TemplateBlob
    end

    Web -->|"1. GET /api/catalog/templates/{id}/content"| CatalogSvc
    Web -->|"2. POST /api/templates + PUT /content (Copy-on-Clone)"| TemplateSvc
```

- **Dedicated Storage Resource:** [`ResourceNames.cs`](../../src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs) defines `TemplateCatalogStorage = "inboxHero-template-catalog-storage"`, provisioned in [`Program.cs`](../../src/Aspire/InboxHero.AppHost/Program.cs) as `catalogBlobs` and referenced exclusively by `templateCatalogService`. Both `TemplateCatalogService` and `EmailTemplateService` use `builder.AddAzureBlobServiceClient(...)` for standardized Aspire connection, health check, and telemetry wiring.
- **Copy-on-Clone / Copy-on-Publish Semantics:** When a tenant chooses a starter template (`useTemplate` in [`template-catalog.component.ts`](../../src/Web/InboxHero.Web/src/app/features/templates/catalog/template-catalog.component.ts)), the client reads the catalog payload and creates a brand-new tenant-owned `EmailTemplate` and `{tenantId}/{templateId}/` blobs in `EmailTemplateService`. Deleting or editing a catalog template never mutates active tenant templates or campaigns, and future community marketplace publishing copies sanitized snapshots across the service boundary rather than sharing foreign keys or blob containers.

### C. In-Process Bounded Thumbnail Worker & SSRF-Guarded Playwright

`EmailTemplateService` decouples thumbnail generation from Kafka self-consumption and hardens headless Chromium execution:

1. **In-Process Bounded Queue (`TemplateThumbnailQueue` + `TemplateThumbnailWorker`):**
   - [`UploadTemplateContentHandler.cs`](../../src/Services/InboxHero.EmailTemplateService/Features/Templates/UploadContent/UploadTemplateContentHandler.cs) persists HTML/design JSON, calls `template.MarkContentUpdated()`, commits `SaveChangesAsync`, and enqueues `(template.TenantId, template.Id)` into [`ITemplateThumbnailQueue.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/ITemplateThumbnailQueue.cs).
   - [`TemplateThumbnailQueue.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/TemplateThumbnailQueue.cs) wraps a bounded `Channel<(Guid TenantId, Guid TemplateId)>` (capacity `128`, `BoundedChannelFullMode.DropOldest` with `itemDropped` cleanup) paired with a `ConcurrentDictionary` for per-template deduplication.
   - [`TemplateThumbnailWorker.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/TemplateThumbnailWorker.cs) drains the channel in a `BackgroundService`, creates an `AsyncServiceScope`, renders and persists the PNG thumbnail, and releases the pending key in `finally`.
   - `EmailTemplateService` removes `AddKafkaConsumer`, `OutboxEventTypeResolver`, `AddKafkaEventsHandler(TopicNames.TemplateEvents)`, and `EmailTemplateContentUpdatedDomainEventHandler`, while keeping `AddKafkaProducer`, `SqlOutboxProcessor<EmailTemplateDbContext>`, and `SqlOutboxCleaner<EmailTemplateDbContext>` so external consumers still receive `template-events`.
2. **Hardened `PlaywrightTemplateThumbnailGenerator`:**
   - Removes runtime `Microsoft.Playwright.Program.Main(["install", "chromium"])` and static install locks (`_playwrightInstalled` / `InstallLock`), delegating browser provisioning to image build / host setup or explicit `Thumbnails:BrowserExecutablePath`.
   - Binds [`ThumbnailGenerationOptions.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/ThumbnailGenerationOptions.cs) (`SectionName = "Thumbnails"`, `Enabled = true`, `BrowserExecutablePath`, `TimeoutMs = 15_000`), returning `null` immediately when disabled or given blank HTML, and catching `PlaywrightException` with an actionable pre-install warning.
   - Intercepts every browser subresource request via `context.RouteAsync("**/*", ...)` and [`ThumbnailUrlSecurityGuard.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/ThumbnailUrlSecurityGuard.cs):
     - Allows only `about:blank`, `data:image/*`, and `http`/`https` URLs to non-internal hosts.
     - Resolves hostnames via DNS (`IsAllowedUrlWithDnsAsync`) and fails closed on resolution failure or any IP in IPv4 `0.0.0.0/8`, `10.0.0.0/8`, `100.64.0.0/10`, `127.0.0.0/8`, `169.254.0.0/16`, `172.16.0.0/12`, `192.168.0.0/16`, IPv6 `::`, `::1`, IPv4-mapped IPv6, `fc00::/7`, `fe80::/10`, `ff00::/8`, or blocked suffixes (`localhost`, `.localhost`, `.local`, `.internal`), aborting blocked requests with `"blockedbyclient"`.

---

## 3. Trade-Offs & Alternatives Considered

| Choice | Alternative Considered | Rationale & Trade-Offs |
| :--- | :--- | :--- |
| **Keep dual SQL Server + PostgreSQL 17 engines** | Migrate all services to PostgreSQL (or all to SQL Server) | **Why chosen:** Avoids rewriting working `UPDLOCK, ROWLOCK, READPAST` workers, planned SQL Server Temporal Tables (`#149`/`#150`), and `pgvector` HNSW / materialized views. **Caveat:** Local and production environments operate two relational database engines. |
| **Separate `inboxHero-template-catalog-storage` Aspire resource** | Share `inboxHero-template-storage` with distinct container names | **Why chosen:** Separating the Aspire connection resource enforces service-level storage isolation, independent IAM/RBAC policies, and clean Aspire topology. **Caveat:** Adds one additional blob resource binding in AppHost. |
| **In-process bounded `Channel` for thumbnails** | Keep Kafka self-consumption on `template-events` | **Why chosen:** Thumbnail rendering is an internal derived asset of `EmailTemplateService`, not cross-service integration; an in-process bounded channel eliminates Kafka consumer group lag, serialization overhead, and duplicate work via `ConcurrentDictionary` dedup. **Caveat:** Pending thumbnail jobs in memory are lost if the pod restarts (acceptable because thumbnails are regenerated on next content save). |
| **Pre-installed Chromium + `RouteAsync` SSRF guard** | Runtime `playwright install chromium` + unrestricted Chromium network | **Why chosen:** Eliminates unpredictable startup latency/failures in locked-down containers and blocks SSRF access to cloud metadata (`169.254.169.254`), `localhost`, and private cluster networks. **Caveat:** Container images or dev machines running with `Thumbnails:Enabled=true` must pre-install Chromium or set `Thumbnails:BrowserExecutablePath`. |

---

## 4. Key Code References

| Component | Purpose | File |
| :--- | :--- | :--- |
| **Aspire Resource Isolation** | `TemplateCatalogStorage` constant and AppHost wiring | [`ResourceNames.cs`](../../src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs), [`Program.cs`](../../src/Aspire/InboxHero.AppHost/Program.cs) |
| **Standardized Blob Clients** | Aspire `AddAzureBlobServiceClient` registration | [`Program.cs` (Catalog)](../../src/Services/InboxHero.TemplateCatalogService/Program.cs), [`Program.cs` (Templates)](../../src/Services/InboxHero.EmailTemplateService/Program.cs) |
| **Thumbnail Queue & Worker** | Bounded channel dedup queue, background worker, and upload trigger | [`ITemplateThumbnailQueue.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/ITemplateThumbnailQueue.cs), [`TemplateThumbnailQueue.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/TemplateThumbnailQueue.cs), [`TemplateThumbnailWorker.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/TemplateThumbnailWorker.cs), [`UploadTemplateContentHandler.cs`](../../src/Services/InboxHero.EmailTemplateService/Features/Templates/UploadContent/UploadTemplateContentHandler.cs) |
| **Hardened Playwright & SSRF Guard** | Options binding, DNS-checked request routing, and pre-installed browser launch | [`ThumbnailGenerationOptions.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/ThumbnailGenerationOptions.cs), [`ThumbnailUrlSecurityGuard.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/ThumbnailUrlSecurityGuard.cs), [`PlaywrightTemplateThumbnailGenerator.cs`](../../src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/PlaywrightTemplateThumbnailGenerator.cs) |
| **Relational Locking & Outbox** | SQL Server `UPDLOCK/READPAST` and PostgreSQL `SKIP LOCKED` | [`SqlOutboxProcessor.cs`](../../src/Shared/InboxHero.Shared/Outbox/SqlOutboxProcessor.cs), [`NpgsqlOutboxProcessor.cs`](../../src/Shared/InboxHero.Shared/Outbox/NpgsqlOutboxProcessor.cs), [`ScheduledCampaignTriggerWorker.cs`](../../src/Services/InboxHero.CampaignService/Infrastructure/Workers/ScheduledCampaignTriggerWorker.cs) |
