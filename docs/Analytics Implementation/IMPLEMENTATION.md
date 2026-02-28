# 📊 Analytics & Aggregation Service – Implementation Guide

## Overview

A new **InboxHero.AnalyticsService** that consumes email-level integration events from the `email-events` Kafka topic (published by `EmailSendingService`), persists raw events in **PostgreSQL**, and serves precomputed aggregates via **PostgreSQL materialized views** for fast querying by the Angular UI and future BI tools.

## Status

- [x] AnalyticsService project wired for PostgreSQL and gRPC
- [x] Analytics database resource added to `ResourceNames` and AppHost
- [x] `CampaignLink` domain + EF Core configuration + initial migration
- [x] `RegisterCampaignLinks` gRPC service with PostgreSQL bulk insert
- [ ] Replace gRPC link registration with event-driven Redis pull (Step 10)
- [ ] Campaign history snapshot via `CampaignStartedDomainEvent` + Redis
- [ ] Kafka event ingestion (`analytics_events`)
- [ ] Materialized views + refresh service
- [ ] Tracking endpoints (`/api/t/c`, `/api/t/o`)
- [ ] Summary endpoints (`/api/analytics/*`)
- [ ] Email sending Fluid integration

> **Why PostgreSQL instead of Cosmos DB + SQL Server?**
>
> The original design used Cosmos DB for raw event storage, an Azure Functions Change Feed trigger for aggregation, and SQL Server for dashboard queries — three moving parts across two projects. Since the AnalyticsService is an **isolated bounded context** (no shared tables with CampaignService or SegmentationService), consolidating into a single PostgreSQL database eliminates:
> - The `InboxHero.AnalyticsService.AzureFunctions` project entirely
> - Cosmos DB provisioning, Change Feed leases, and checkpoint management
> - Cross-database aggregation complexity
>
> PostgreSQL handles both the append-only event store **and** read-optimized aggregates in one engine, using:
> - `INSERT ... ON CONFLICT DO NOTHING` for idempotent event ingestion
> - **Materialized views** with `REFRESH MATERIALIZED VIEW CONCURRENTLY` for dashboard rollups
> - `COUNT(DISTINCT ...) FILTER (WHERE ...)` for unique opens/clicks — no HyperLogLog needed
> - Declarative table partitioning for future scale

### Architecture Fit

```
EmailSendingService                     AnalyticsService
┌──────────────────────┐   Kafka        ┌──────────────────────────────────────┐
│ EmailSenderActor      │               │                                      │
│  → EmailSentEvent     │               │  KafkaEventIngestionHandler          │
│  → EmailFailedEvent   ├──────────────►│    ↓                                 │
│                       │ email-events  │  PostgreSQL                          │
└──────────────────────┘               │    ├── analytics_events (raw, append) │
                                        │    ├── campaign_links (link registry)│
                                        │    ├── campaign_snapshots (history)  │
                                        │    ├── campaign_recipients (history) │
CampaignService                         │    ├── mv_campaign_summaries (view)  │
┌──────────────────────┐   Kafka       │    └── mv_campaign_link_summaries     │
│ CampaignStarting     ├──────────────►│                                      │
│  DomainEventHandler  │               │  MaterializedViewRefreshService      │
│ (extract links from  │               │    → REFRESH CONCURRENTLY (30s)      │
│  HTML, cache in Redis)│               │                                      │
└──────────────────────┘               │  Minimal API (read + tracking)       │
Email Recipient                         │    ↓                                 │
┌──────────────────────┐   HTTP        │  GET /api/t/c/{linkId}  → 302        │
│ Clicks tracked link  ├──────────────►│    → log LinkClickedEvent            │
│ Opens email (pixel)  ├──────────────►│  GET /api/t/o/{cid}/{ctid} → 1×1 GIF│
└──────────────────────┘               │    → log EmailOpenedEvent            │
                                        └──────────────────────────────────────┘
                                                         ↓
                                               Angular UI / Reporting / BI
```

### Key Design Decisions

1. **Kafka → PostgreSQL ingestion** — A hosted Kafka consumer writes every `email-events` message to the `analytics_events` table as an immutable row using `INSERT ... ON CONFLICT DO NOTHING` for idempotency.
2. **Materialized view aggregation** — A `BackgroundService` refreshes PostgreSQL materialized views every 30 seconds using `REFRESH MATERIALIZED VIEW CONCURRENTLY`, providing near real-time aggregation without Change Feed infrastructure.
3. **Single database for everything** — Raw events, link registrations, and precomputed aggregates all live in one PostgreSQL database. No Cosmos DB, no Azure Functions, no cross-database bridging.
4. **Dead-letter topic** — Events that fail ingestion after retries are forwarded to `analytics-events-dlq` for manual inspection, consistent with every other InboxHero service.
5. **Idempotency** — Each event carries a stable `id`; PostgreSQL `INSERT ... ON CONFLICT DO NOTHING` ensures duplicate Kafka messages are silently dropped.
6. **Shared conventions** — Uses `InboxHero.Shared.Aspire` (`ResourceNames`, `TopicNames`), `InboxHero.Shared.Kernel` (base records), and `InboxHero.Shared.Contracts` (shared DTOs).
7. **Link tracking via URL rewriting** — During campaign preparation, the `CampaignStartingDomainEventHandler` extracts all `<a href>` links from the HTML template, replaces the original URLs with `{{link_N}}` Fluid placeholders, and caches the links in Redis. The `CampaignStartedDomainEvent` carries the Redis keys so AnalyticsService can persist `campaign_links` without any direct gRPC call.
8. **Open tracking via pixel** — The `EmailSenderActor` appends a 1×1 transparent GIF `<img>` tag to every email. When the recipient's email client loads the image, the AnalyticsService logs an `EmailOpenedEvent`.
9. **Polyglot persistence** — CampaignService and SegmentationService keep SQL Server. AnalyticsService uses PostgreSQL. Each bounded context owns its database engine — no shared tables, no cross-database joins.

---

## Step-by-Step Implementation

---

### Step 1 — Create the Project

Create one project (no Azure Functions needed — materialized views replace the Change Feed):

| Project | Purpose |
|---------|---------|
| `src/Services/InboxHero.AnalyticsService/InboxHero.AnalyticsService.csproj` | ASP.NET Core host — Kafka consumer, Minimal APIs, materialized view refresh, DI root |

#### `InboxHero.AnalyticsService.csproj`

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Aspire.Confluent.Kafka" />
    <PackageReference Include="Aspire.Npgsql.EntityFrameworkCore.PostgreSQL" />
    <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design" PrivateAssets="all" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\Aspire\InboxHero.ServiceDefaults\InboxHero.ServiceDefaults.csproj" />
    <ProjectReference Include="..\..\Shared\InboxHero.Shared\InboxHero.Shared.csproj" />
    <ProjectReference Include="..\..\Shared\InboxHero.Shared.Kernel\InboxHero.Shared.Kernel.csproj" />
    <ProjectReference Include="..\..\Shared\InboxHero.Shared.Contracts\InboxHero.Shared.Contracts.csproj" />
  </ItemGroup>

</Project>
```

Add to the solution:

```bash
dotnet sln add src/Services/InboxHero.AnalyticsService/InboxHero.AnalyticsService.csproj
```

---

### Step 2 — Register Shared Topic & Resource Names

Add to `src/Aspire/InboxHero.Shared.Aspire/TopicNames.cs`:

```csharp
public const string AnalyticsEvents = "analytics-events";
public const string AnalyticsEventsDlq = "analytics-events-dlq";
```

Add to `src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs`:

```csharp
public const string AnalyticsDb = "analyticsDb";
```

---

### Step 3 — Register in Aspire AppHost

In `src/Aspire/InboxHero.AppHost/Program.cs`:

```csharp
// PostgreSQL for analytics (raw events + aggregates + link registry)
var analyticsPostgres = builder.AddPostgres("analytics-postgres")
    .WithPgAdmin()
    .WithLifetime(ContainerLifetime.Persistent);

var analyticsDb = analyticsPostgres.AddDatabase(ResourceNames.AnalyticsDb);

// Analytics Service — Kafka consumer + Minimal API + materialized view refresh
var analyticsService = builder.AddProject<Projects.InboxHero_AnalyticsService>(
        "inboxhero-analyticsservice")
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(analyticsDb)
    .WaitFor(analyticsPostgres)
    .EnsureTopicExists(kafka, TopicNames.AnalyticsEvents)
    .EnsureTopicExists(kafka, TopicNames.AnalyticsEventsDlq);

// Add analytics service to the API Gateway
apiGateway
    .WithReference(analyticsService)
    .WaitFor(analyticsService);

// NOTE: CampaignService does NOT reference AnalyticsService.
// AnalyticsService consumes the CampaignStartedDomainEvent from Kafka
// and reads campaign data from Redis — fully decoupled.
```

> **What was removed:** No Cosmos DB database, no Azure Functions project, no Azure Storage for function host, no `WaitFor(sqlServer)`. One PostgreSQL container replaces all of it.

---

### Step 4 — Define the Event Models (C# Records)

All raw events are stored in PostgreSQL's `analytics_events` table as **immutable, append-only** rows.

> **DDD in the AnalyticsService — where it fits, and where it doesn't:**
>
> The AnalyticsService is fundamentally different from CampaignService or SegmentationService.
> It has **no rich aggregate behavior** — no state transitions, no invariants to protect, no
> domain events to raise. It's a **read-heavy analytics pipeline**: ingest events, store them,
> aggregate, serve.
>
> However, the codebase conventions still apply:
>
> | DDD building block | CampaignService | AnalyticsService |
> |---|---|---|
> | `Domain/` | `Campaign` aggregate with behavior | `CampaignLink` entity (link registry) |
> | `Domain/` | `CampaignStatus` value object | `AnalyticsEvent` (append-only record, no behavior) |
> | `Events/` | `CampaignCreatedDomainEvent` | ❌ No domain events (events are *consumed*, not *raised*) |
> | `Features/` | `Create/`, `Schedule/`, `Get/` slices | `TrackClick/`, `TrackOpen/`, `GetCampaignSummary/` slices |
> | `Infrastructure/` | `CampaignDbContext`, EF configs | `AnalyticsDbContext`, EF configs, Kafka handler |
> | `Grpc/` | gRPC services | `RegisterCampaignLinksGrpcService` |

Create `src/Services/InboxHero.AnalyticsService/Domain/`:

#### `AnalyticsEvent.cs`

```csharp
namespace InboxHero.AnalyticsService.Domain;

/// <summary>
/// Raw analytics event — immutable, append-only.
/// This is NOT an aggregate root — it has no behavior, no state transitions.
/// It's a pure data record persisted for audit and aggregation.
/// The <see cref="Id"/> is deterministic to guarantee idempotency via ON CONFLICT DO NOTHING.
/// </summary>
public sealed class AnalyticsEvent
{
    public string Id { get; set; } = default!;
    public string EventType { get; set; } = default!;
    public Guid CampaignId { get; set; }
    public Guid ContactId { get; set; }
    public Guid TenantId { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public Guid? LinkId { get; set; }
    public string? Url { get; set; }
    public string? UserAgent { get; set; }
    public string? IpHash { get; set; }
}
```

Create `src/Services/InboxHero.AnalyticsService/Domain/CampaignRecipient.cs`:

```csharp
namespace InboxHero.AnalyticsService.Domain;

/// <summary>
/// A single recipient of a campaign — stored at campaign start time.
/// Dynamic schema is stored in <see cref="ContactContent"/> (jsonb).
/// </summary>
public sealed class CampaignRecipient
{
    public Guid Id { get; set; }
    public Guid CampaignId { get; set; }
    public Guid TenantId { get; set; }
    public Guid ContactId { get; set; }
    public string ContactContent { get; set; } = default!;
    public DateTimeOffset CreatedAt { get; set; }
}
```

> **Why `AnalyticsEvent` doesn't extend `Entity` or `AuditableEntity`:**
>
> The shared `Entity` base class (from `InboxHero.Shared.Kernel`) provides `Guid Id`,
> `Guid TenantId`, and domain event support. `AnalyticsEvent` doesn't use any of these:
> - Its `Id` is a `string` (deterministic, e.g., `{campaignId}-{contactId}-EmailSent-{ticks}`)
> - It has no domain events (it *is* an event, it doesn't *raise* events)
> - It has no auditable fields (`CreatedAt`, `LastModifiedAt`, `Version`) — it's immutable
>
> Forcing it into the `Entity` hierarchy would add unused fields and misleading semantics.

#### `CampaignLink.cs`

```csharp
namespace InboxHero.AnalyticsService.Domain;

/// <summary>
/// Stores the mapping from a tracked linkId back to the original URL.
/// Registered once per campaign by CampaignStartingDomainEventHandler;
/// read on every click-through redirect.
///
/// This is a simple entity — no aggregate behavior needed.
/// Link registration is a one-time write; click tracking reads it.
/// </summary>
public sealed class CampaignLink
{
    public Guid LinkId { get; set; }
    public Guid CampaignId { get; set; }
    public Guid TenantId { get; set; }
    public string OriginalUrl { get; set; } = default!;
    public int Position { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
```
```

---

### Step 5 — Kafka Event Ingestion (PostgreSQL Writer)

Create `src/Services/InboxHero.AnalyticsService/Infrastructure/KafkaEventIngestionHandler.cs`:

A `BackgroundService` that consumes the `email-events` topic and writes each event to the `analytics_events` PostgreSQL table.

```csharp
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class KafkaEventIngestionHandler(
    IConsumer<string, string> consumer,
    IServiceScopeFactory scopeFactory,
    ILogger<KafkaEventIngestionHandler> logger) : BackgroundService
{
    private const string Topic = "email-events";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        consumer.Subscribe(Topic);

        while (!stoppingToken.IsCancellationRequested)
        {
            var result = consumer.Consume(stoppingToken);
            if (result?.Message is null) continue;

            try
            {
                var doc = JsonSerializer.Deserialize<JsonElement>(result.Message.Value);

                var id = doc.GetProperty("id").GetString()!;
                var eventType = doc.GetProperty("eventType").GetString()!;
                var campaignId = Guid.Parse(doc.GetProperty("campaignId").GetString()!);
                var contactId = Guid.Parse(doc.GetProperty("contactId").GetString()!);
                var tenantId = Guid.Parse(doc.GetProperty("tenantId").GetString()!);
                var timestamp = doc.GetProperty("timestamp").GetDateTimeOffset();

                Guid? linkId = doc.TryGetProperty("linkId", out var lid)
                    ? Guid.Parse(lid.GetString()!) : null;
                var url = doc.TryGetProperty("url", out var u) ? u.GetString() : null;
                var userAgent = doc.TryGetProperty("userAgent", out var ua) ? ua.GetString() : null;
                var ipHash = doc.TryGetProperty("ipHash", out var ip) ? ip.GetString() : null;

                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();

                // Idempotent insert — duplicate event IDs are silently ignored
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO analytics_events
                        (id, event_type, campaign_id, contact_id, tenant_id, timestamp,
                         link_id, url, user_agent, ip_hash)
                    VALUES
                        ({id}, {eventType}, {campaignId}, {contactId}, {tenantId}, {timestamp},
                         {linkId}, {url}, {userAgent}, {ipHash})
                    ON CONFLICT (id) DO NOTHING
                    """, stoppingToken);

                consumer.Commit(result);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to ingest event, forwarding to DLQ");
                // Publish to analytics-events-dlq (implementation omitted for brevity)
            }
        }
    }
}
```

> **PostgreSQL advantage**: `INSERT ... ON CONFLICT DO NOTHING` is a single atomic statement —
> no need for `FindAsync` + conditional `Add` + `SaveChanges`. If Kafka redelivers the same
> event, it's silently dropped by the unique constraint on `id`.

---

### Step 6 — PostgreSQL Schema (EF Core + Raw SQL)

> **PostgreSQL conventions**: EF Core with Npgsql uses `snake_case` naming by default.
> Table and column names below follow PostgreSQL conventions.

#### `AnalyticsDbContext.cs`

```csharp
using InboxHero.AnalyticsService.Domain;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class AnalyticsDbContext(DbContextOptions<AnalyticsDbContext> options)
    : DbContext(options)
{
    public DbSet<AnalyticsEvent> AnalyticsEvents => Set<AnalyticsEvent>();
    public DbSet<CampaignLink> CampaignLinks => Set<CampaignLink>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AnalyticsEvent>(b =>
        {
            b.ToTable("analytics_events");
            b.HasKey(e => e.Id);
            b.HasIndex(e => e.CampaignId);
            b.HasIndex(e => new { e.CampaignId, e.EventType });
            b.HasIndex(e => new { e.CampaignId, e.ContactId, e.EventType });
            b.Property(e => e.Url).HasMaxLength(2048);
        });

        modelBuilder.Entity<CampaignLink>(b =>
        {
            b.ToTable("campaign_links");
            b.HasKey(e => e.LinkId);
            b.HasIndex(e => e.CampaignId);
            b.Property(e => e.OriginalUrl).HasMaxLength(2048);
        });
    }
}
```

#### Materialized Views (created via EF migration raw SQL)

Add these to the initial migration's `Up()` method:

```csharp
// In the migration file:
protected override void Up(MigrationBuilder migrationBuilder)
{
    // ... EF-generated table creation ...

    // Campaign-level aggregates
    migrationBuilder.Sql("""
        CREATE MATERIALIZED VIEW mv_campaign_summaries AS
        SELECT
            campaign_id,
            tenant_id,
            COUNT(*) FILTER (WHERE event_type = 'EmailSent') AS emails_sent,
            COUNT(*) FILTER (WHERE event_type = 'EmailOpened') AS emails_opened,
            COUNT(DISTINCT contact_id) FILTER (WHERE event_type = 'EmailOpened') AS unique_opens,
            COUNT(*) FILTER (WHERE event_type = 'LinkClicked') AS total_clicks,
            COUNT(DISTINCT contact_id) FILTER (WHERE event_type = 'LinkClicked') AS unique_clicks
        FROM analytics_events
        GROUP BY campaign_id, tenant_id;
        """);

    migrationBuilder.Sql("""
        CREATE UNIQUE INDEX ON mv_campaign_summaries (campaign_id);
        """);

    // Link-level aggregates
    migrationBuilder.Sql("""
        CREATE MATERIALIZED VIEW mv_campaign_link_summaries AS
        SELECT
            campaign_id,
            link_id,
            COUNT(*) AS total_clicks,
            COUNT(DISTINCT contact_id) AS unique_clicks
        FROM analytics_events
        WHERE event_type = 'LinkClicked' AND link_id IS NOT NULL
        GROUP BY campaign_id, link_id;
        """);

    migrationBuilder.Sql("""
        CREATE UNIQUE INDEX ON mv_campaign_link_summaries (campaign_id, link_id);
        """);
}

protected override void Down(MigrationBuilder migrationBuilder)
{
    migrationBuilder.Sql("DROP MATERIALIZED VIEW IF EXISTS mv_campaign_link_summaries;");
    migrationBuilder.Sql("DROP MATERIALIZED VIEW IF EXISTS mv_campaign_summaries;");
    // ... EF-generated table drops ...
}
```

> **PostgreSQL-specific features used:**
> * `COUNT(*) FILTER (WHERE ...)` — conditional aggregation without `CASE WHEN` (PostgreSQL-only syntax)
> * `COUNT(DISTINCT contact_id) FILTER (...)` — unique opens/clicks computed directly, no HyperLogLog needed
> * `MATERIALIZED VIEW` with `UNIQUE INDEX` — enables `REFRESH CONCURRENTLY` (non-blocking reads during refresh)
> * `INSERT ... ON CONFLICT DO NOTHING` — idempotent event ingestion in one atomic statement

Generate the initial migration:

```bash
cd src/Services/InboxHero.AnalyticsService
dotnet ef migrations add InitialCreate --output-dir Infrastructure/Migrations
```

Then add the raw SQL for materialized views to the generated migration file.

---

### Step 7 — Materialized View Refresh Service

Create `src/Services/InboxHero.AnalyticsService/Infrastructure/MaterializedViewRefreshService.cs`:

A `BackgroundService` that refreshes the materialized views every 30 seconds. This replaces the Change Feed Azure Function — no checkpoint management, no lease containers, no separate project.

```csharp
using Microsoft.EntityFrameworkCore;

namespace InboxHero.AnalyticsService.Infrastructure;

/// <summary>
/// Periodically refreshes PostgreSQL materialized views so dashboard queries
/// return near real-time aggregates. Uses CONCURRENTLY so reads are never blocked.
/// </summary>
public sealed class MaterializedViewRefreshService(
    IServiceScopeFactory scopeFactory,
    ILogger<MaterializedViewRefreshService> logger) : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Wait for initial data before first refresh
        await Task.Delay(RefreshInterval, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();

                // CONCURRENTLY = non-blocking: reads continue during refresh
                // Requires a UNIQUE INDEX on the materialized view (created in migration)
                await db.Database.ExecuteSqlRawAsync(
                    "REFRESH MATERIALIZED VIEW CONCURRENTLY mv_campaign_summaries",
                    stoppingToken);

                await db.Database.ExecuteSqlRawAsync(
                    "REFRESH MATERIALIZED VIEW CONCURRENTLY mv_campaign_link_summaries",
                    stoppingToken);

                logger.LogDebug("Materialized views refreshed");
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Failed to refresh materialized views");
            }

            await Task.Delay(RefreshInterval, stoppingToken);
        }
    }
}
```

> **How `REFRESH MATERIALIZED VIEW CONCURRENTLY` works:**
>
> 1. PostgreSQL builds the new view data in a temporary structure
> 2. Compares with existing data using the unique index
> 3. Applies incremental diffs (insert/update/delete rows)
> 4. **Reads are never blocked** — the old data remains available throughout
>
> Without `CONCURRENTLY`, a refresh takes an exclusive lock and blocks all queries.
> The `UNIQUE INDEX` on `campaign_id` (created in Step 6) is **required** for `CONCURRENTLY` to work.

> **vs. the original Change Feed Azure Function:**
>
> | | Change Feed + Azure Function | Materialized View Refresh |
> |---|---|---|
> | Projects | 2 (service + functions) | **1** (service only) |
> | Infrastructure | Cosmos DB + leases + Storage | **None** (just PostgreSQL) |
> | Unique counts | HyperLogLog or Cosmos query | `COUNT(DISTINCT ...)` built-in |
> | Refresh latency | ~seconds (Change Feed) | ~30 seconds (configurable) |
> | Checkpoint management | Azure Functions runtime | **None** |
> | Re-aggregation | Delete leases container | `REFRESH MATERIALIZED VIEW` |
```

---

### Step 8 — Minimal API Endpoints (Tracking + Read)

In `src/Services/InboxHero.AnalyticsService/Program.cs`, register:
- **Minimal API** endpoints for the Angular UI (read-only)
- **Tracking endpoints** (`/api/t/c`, `/api/t/o`) for email recipients

> **No gRPC registration in AnalyticsService.** Link registration is handled by
> the `CampaignStartedDomainEvent` + Redis pull (Step 10).

#### 8.1 — `Program.cs`

```csharp
using InboxHero.AnalyticsService.Features.Links.TrackClick;
using InboxHero.AnalyticsService.Features.Opens.TrackOpen;
using InboxHero.AnalyticsService.Features.Summaries.GetCampaignSummary;
using InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;
using InboxHero.AnalyticsService.Grpc.Services;
using InboxHero.AnalyticsService.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddKafkaConsumer<string, string>("kafka");
builder.AddKafkaProducer<string, string>("kafka");

// PostgreSQL via Aspire integration
builder.AddNpgsqlDbContext<AnalyticsDbContext>("analyticsDb");

// Background services
builder.Services.AddHostedService<KafkaEventIngestionHandler>();
builder.Services.AddHostedService<MaterializedViewRefreshService>();

var app = builder.Build();
app.MapDefaultEndpoints();

// ── gRPC: Link registration (called by CampaignService) ──────────

// ── Features (vertical slices) ──────────────────────────────────────

app.MapGetCampaignSummary();
app.MapGetLinkSummaries();
app.MapTrackClick();
app.MapTrackOpen();

app.Run();
```

> **Vertical slices** — same pattern as CampaignService (`Features/Campaigns/Get/`, `Features/Campaigns/Create/`).
> Each endpoint is a self-contained file with its own DTO and handler. No shared "controllers".

#### 8.4 — Features (Vertical Slices)

##### `Features/Summaries/GetCampaignSummary/GetCampaignSummaryEndpoint.cs`

```csharp
using InboxHero.AnalyticsService.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.AnalyticsService.Features.Summaries.GetCampaignSummary;

public static class GetCampaignSummaryEndpoint
{
    public static void MapGetCampaignSummary(this WebApplication app)
    {
        app.MapGet("/api/analytics/campaigns/{campaignId:guid}", async (
            Guid campaignId, AnalyticsDbContext db) =>
        {
            var summary = await db.Database
                .SqlQuery<CampaignSummaryDto>($"""
                    SELECT campaign_id, tenant_id, emails_sent, emails_opened,
                           unique_opens, total_clicks, unique_clicks
                    FROM mv_campaign_summaries
                    WHERE campaign_id = {campaignId}
                    """)
                .FirstOrDefaultAsync();

            return summary is null ? Results.NotFound() : Results.Ok(summary);
        });
    }
}

public sealed record CampaignSummaryDto(
    Guid CampaignId, Guid TenantId,
    int EmailsSent, int EmailsOpened, int UniqueOpens,
    int TotalClicks, int UniqueClicks);
```

##### `Features/Summaries/GetLinkSummaries/GetLinkSummariesEndpoint.cs`

```csharp
using InboxHero.AnalyticsService.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;

public static class GetLinkSummariesEndpoint
{
    public static void MapGetLinkSummaries(this WebApplication app)
    {
        app.MapGet("/api/analytics/campaigns/{campaignId:guid}/links", async (
            Guid campaignId, AnalyticsDbContext db) =>
        {
            var links = await db.Database
                .SqlQuery<LinkSummaryDto>($"""
                    SELECT campaign_id, link_id, total_clicks, unique_clicks
                    FROM mv_campaign_link_summaries
                    WHERE campaign_id = {campaignId}
                    """)
                .ToListAsync();

            return Results.Ok(links);
        });
    }
}

public sealed record LinkSummaryDto(
    Guid CampaignId, Guid LinkId,
    int TotalClicks, int UniqueClicks);
```

##### `Features/Links/TrackClick/TrackClickEndpoint.cs`

```csharp
using System.Text.Json;
using Confluent.Kafka;
using InboxHero.AnalyticsService.Infrastructure;

namespace InboxHero.AnalyticsService.Features.Links.TrackClick;

public static class TrackClickEndpoint
{
    public static void MapTrackClick(this WebApplication app)
    {
        // Called when a recipient clicks a tracked link in an email.
        // Logs the click event to Kafka and redirects (302) to the original URL.
        app.MapGet("/api/t/c/{linkId:guid}", async (
            Guid linkId,
            [FromQuery(Name = "cid")] Guid campaignId,
            [FromQuery(Name = "ctid")] Guid contactId,
            HttpContext httpContext,
            AnalyticsDbContext db,
            IProducer<string, string> kafkaProducer) =>
        {
            var link = await db.CampaignLinks.FindAsync(linkId);
            if (link is null)
                return Results.NotFound();

            var clickEvent = new
            {
                id = $"{campaignId}-{contactId}-LinkClicked-{linkId}-{DateTimeOffset.UtcNow.Ticks}",
                eventType = "LinkClicked",
                campaignId,
                contactId,
                tenantId = link.TenantId,
                linkId,
                url = link.OriginalUrl,
                userAgent = httpContext.Request.Headers.UserAgent.ToString(),
                ipHash = IpHashHelper.Compute(httpContext.Connection.RemoteIpAddress?.ToString()),
                timestamp = DateTimeOffset.UtcNow
            };

            _ = kafkaProducer.ProduceAsync("email-events", new Message<string, string>
            {
                Key = campaignId.ToString(),
                Value = JsonSerializer.Serialize(clickEvent),
                Headers = new Headers { { "event-type", "LinkClicked"u8.ToArray() } }
            });

            return Results.Redirect(link.OriginalUrl, permanent: false);
        });
    }
}
```

##### `Features/Opens/TrackOpen/TrackOpenEndpoint.cs`

```csharp
using System.Text.Json;
using Confluent.Kafka;
using InboxHero.AnalyticsService.Features.Summaries.GetCampaignSummary;
using InboxHero.AnalyticsService.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.AnalyticsService.Features.Opens.TrackOpen;

public static class TrackOpenEndpoint
{
    public static void MapTrackOpen(this WebApplication app)
    {
        // Called when a recipient's email client loads the 1×1 transparent GIF.
        // Logs the open event to Kafka and returns the tracking pixel.
        app.MapGet("/api/t/o/{campaignId:guid}/{contactId:guid}", async (
            Guid campaignId,
            Guid contactId,
            HttpContext httpContext,
            AnalyticsDbContext db,
            IProducer<string, string> kafkaProducer) =>
        {
            var summary = await db.Database
                .SqlQuery<CampaignSummaryDto>($"""
                    SELECT campaign_id, tenant_id, emails_sent, emails_opened,
                           unique_opens, total_clicks, unique_clicks
                    FROM mv_campaign_summaries
                    WHERE campaign_id = {campaignId}
                    """)
                .FirstOrDefaultAsync();
            var tenantId = summary?.TenantId ?? Guid.Empty;

            var openEvent = new
            {
                id = $"{campaignId}-{contactId}-EmailOpened-{DateTimeOffset.UtcNow.Ticks}",
                eventType = "EmailOpened",
                campaignId,
                contactId,
                tenantId,
                userAgent = httpContext.Request.Headers.UserAgent.ToString(),
                ipHash = IpHashHelper.Compute(httpContext.Connection.RemoteIpAddress?.ToString()),
                timestamp = DateTimeOffset.UtcNow
            };

            _ = kafkaProducer.ProduceAsync("email-events", new Message<string, string>
            {
                Key = campaignId.ToString(),
                Value = JsonSerializer.Serialize(openEvent),
                Headers = new Headers { { "event-type", "EmailOpened"u8.ToArray() } }
            });

            var pixel = Convert.FromBase64String(
                "R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

            return Results.File(pixel, "image/gif");
        });
    }
}
```

##### `Infrastructure/IpHashHelper.cs`

```csharp
using System.Security.Cryptography;
using System.Text;

namespace InboxHero.AnalyticsService.Infrastructure;

public static class IpHashHelper
{
    public static string? Compute(string? ip)
    {
        if (ip is null) return null;
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(ip));
        return Convert.ToHexStringLower(bytes);
    }
}
```

> **Key points:**
> * **Vertical slices** — each endpoint in its own file under `Features/`, matching CampaignService conventions.
> * **No gRPC** for link registration — links are cached in Redis and consumed via `CampaignStartedDomainEvent`.
> * **HTTP** for tracking endpoints — called by email recipients' browsers, not internal services.
> * Both tracking endpoints use **fire-and-forget** Kafka publishing to keep latency minimal.
> * Dashboard endpoints query **materialized views**, not the raw `analytics_events` table.

---

### Step 9 — Folder Structure

```
src/Services/InboxHero.AnalyticsService/
├── Domain/
│   ├── AnalyticsEvent.cs
│   ├── CampaignLink.cs
│   ├── CampaignSnapshot.cs
│   └── CampaignRecipient.cs
├── Features/
│   ├── Links/
│   │   └── TrackClick/
│   │       └── TrackClickEndpoint.cs
│   ├── Opens/
│   │   └── TrackOpen/
│   │       └── TrackOpenEndpoint.cs
│   └── Summaries/
│       ├── GetCampaignSummary/
│       │   └── GetCampaignSummaryEndpoint.cs
│       └── GetLinkSummaries/
│           └── GetLinkSummariesEndpoint.cs
├── Infrastructure/
│   ├── AnalyticsDbContext.cs
│   ├── IpHashHelper.cs
│   ├── KafkaEventIngestionHandler.cs
│   ├── MaterializedViewRefreshService.cs
│   └── Migrations/
├── Program.cs
└── appsettings.json
```

> **DDD alignment with the rest of the codebase:**
>
> | Folder | CampaignService | AnalyticsService |
> |---|---|---|
> | `Domain/` | `Campaign.cs` (aggregate), `CampaignStatus.cs` (value object) | `CampaignLink.cs` (entity), `CampaignSnapshot.cs`, `CampaignRecipient.cs`, `AnalyticsEvent.cs` |
> | `Events/` | `CampaignDomainEvents.cs` | ✗ (events are *consumed*, not *raised*) |
> | `EventHandlers/` | `CampaignStartingDomainEventHandler.cs` | ✗ (no domain events to handle) |
> | `Features/` | `Create/`, `Get/`, `List/`, `Schedule/` | `TrackClick/`, `TrackOpen/`, `GetCampaignSummary/`, `GetLinkSummaries/` |
> | `Infrastructure/` | `CampaignDbContext`, EF configs, migrations | `AnalyticsDbContext`, Kafka handler, view refresh service |
> | `Grpc/` | `ListCampaignsService` | *(none — event-driven)* |

> **No `InboxHero.AnalyticsService.AzureFunctions` project** — materialized views replaced the Change Feed aggregator entirely.

---

### Step 10 — Campaign History Snapshot (Event-Driven via Redis Keys)

> **Problem:** The contacts, segment, and email template are cached in Redis with a 30-day TTL.
> After the TTL expires, there is no record of *who* received a campaign, *which segment* was
> used, or *what HTML* was sent. The AnalyticsService needs a permanent snapshot for historical
> reporting and audit.

> **Design change: Event-driven pull instead of gRPC push**
>
> The original design had CampaignService push data to AnalyticsService via gRPC (`RegisterCampaign`
> + `StreamCampaignRecipients`). This created a direct dependency from CampaignService → AnalyticsService
> in the AppHost, added proto definitions, and required client streaming for 100K+ contacts.
>
> Instead, both EmailSendingService and AnalyticsService consume the **same Kafka event**
> (`CampaignStartedDomainEvent` from the `campaign-events` topic) and pull data from **Redis**
> using the cache keys embedded in the event. CampaignService doesn't know AnalyticsService exists.
>
> | | gRPC push (old) | Event + Redis pull (new) |
> |---|---|---|
> | CampaignService → Analytics dependency | Yes (gRPC client, proto, AppHost ref) | **None** |
> | Extra gRPC calls at campaign start | 2 (unary + client streaming) | **0** |
> | Proto files for snapshot | `registerCampaign.proto` | **None** |
> | 100K contacts transfer | gRPC client streaming + batch insert | **Redis HSCAN** → batch insert |
> | Trigger for AnalyticsService | gRPC call from CampaignService | **Kafka event** (same as EmailSendingService) |
> | Coupling | CampaignService knows about AnalyticsService | CampaignService publishes event, doesn't care who consumes |
>
> **How it works:**
> 1. `CampaignStartingDomainEventHandler` caches everything in Redis (already happens)
> 2. `campaign.Start()` raises `CampaignStartedDomainEvent` → outbox → `campaign-events` topic
> 3. EmailSendingService consumes the event → reads from Redis → sends emails (already happens)
> 4. AnalyticsService consumes the **same event** → reads from Redis → persists to PostgreSQL (**new**)

> **Dynamic recipient schema → store as JSONB per recipient**
>
> The recipient schema can change over time. Store recipients in a separate
> `campaign_recipients` table with columns:
> - `ContactId` (for lookups/joins)
> - `ContactContent` (`jsonb`) containing the dynamic payload
>
> This avoids schema migrations for every contact field change while still
> letting you index `CampaignId` + `ContactId` and keep `RecipientCount`
> in `campaign_snapshots` for fast aggregation.

#### 10.1 — Enrich `CampaignStartedDomainEvent` with Redis Cache Keys

Update `src/Services/InboxHero.CampaignService/Domain/CampaignDomainEvents.cs`:

```csharp
public sealed record CampaignStartedDomainEvent(
    Guid Id,
    Guid TenantId,
    // Redis cache keys — both EmailSendingService and AnalyticsService use these
    string ContactsCacheKey,
    string HtmlTemplateCacheKey,
    string MetadataCacheKey,
    string LinksCacheKey) : DomainEvent, IRequest;
```

Update `Campaign.Start()` to pass the cache keys:

```csharp
public void Start(string contactsCacheKey, string htmlTemplateCacheKey,
    string metadataCacheKey, string linksCacheKey)
{
    if (Status != CampaignStatus.Starting)
        throw new BadRequestException("Cannot start a campaign that is not in the starting state.");

    Status = CampaignStatus.Running;
    LastModifiedAt = DateTime.UtcNow;

    AddDomainEvent(new CampaignStartedDomainEvent(
        Id: Id,
        TenantId: TenantId,
        ContactsCacheKey: contactsCacheKey,
        HtmlTemplateCacheKey: htmlTemplateCacheKey,
        MetadataCacheKey: metadataCacheKey,
        LinksCacheKey: linksCacheKey
    ));
}
```

Update `CampaignStartingDomainEventHandler.Handle()`:

```csharp
public async Task Handle(CampaignStartingDomainEvent request, CancellationToken cancellationToken)
{
    // ... existing campaign lookup + Starting() ...

    var contactsCacheKey = GetCacheKey(campaign.TenantId, campaign.Id);
    var htmlTemplateCacheKey = $"{CacheHtmlTemplateKeyPrefix}:{campaign.TenantId}:{campaign.Id}";
    var metadataCacheKey = $"{CacheMetadataKeyPrefix}:{campaign.TenantId}:{campaign.Id}";
    var linksCacheKey = $"{CachceLinksKeyPrefix}:{campaign.TenantId}:{campaign.Id}";
    var ttl = TimeSpan.FromDays(30);

    await CacheContacts(request, campaign, contactsCacheKey, ttl, cancellationToken);
    await CacheHtmlTemplate(campaign, ttl, cancellationToken);
    await CacheCampaignMetadata(campaign, ttl);

    // Pass cache keys into the domain event — both services consume this
    campaign.Start(contactsCacheKey, htmlTemplateCacheKey, metadataCacheKey, linksCacheKey);
    await dbContext.SaveChangesAsync(cancellationToken);
}
```

> **Key insight:** The cache keys are deterministic (`campaign:contacts:{tenantId}:{campaignId}`),
> so they *could* be reconstructed by consumers. But embedding them in the event is cleaner:
> - No coupling to the key format — if the prefix changes, only the publisher changes
> - The event is self-describing — consumers don't need to know CampaignService conventions
> - Same pattern as including a blob URL in an event instead of reconstructing it

#### 10.2 — Domain Models (AnalyticsService)

Create `src/Services/InboxHero.AnalyticsService/Domain/CampaignSnapshot.cs`:

```csharp
namespace InboxHero.AnalyticsService.Domain;

/// <summary>
/// Point-in-time snapshot of a campaign's metadata, segment, and template.
/// Written once when the campaign starts; never updated.
/// Recipients are stored separately in <see cref="CampaignRecipient"/>.
/// </summary>
public sealed class CampaignSnapshot
{
    public Guid Id { get; set; }
    public Guid CampaignId { get; set; }
    public Guid TenantId { get; set; }

    // Campaign metadata
    public string CampaignName { get; set; } = default!;
    public string FromName { get; set; } = default!;
    public string FromEmail { get; set; } = default!;
    public string Subject { get; set; } = default!;

    // Segment info
    public Guid SegmentId { get; set; }
    public string SegmentName { get; set; } = default!;

    // Template snapshot (the modified HTML with {{link_N}} placeholders)
    public Guid TemplateId { get; set; }
    public string HtmlTemplate { get; set; } = default!;

    public int RecipientCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
```

#### 10.3 — EF Core Configuration

Create `src/Services/InboxHero.AnalyticsService/Infrastructure/DbContexts/CampaignSnapshotEntityTypeConfiguration.cs`:

```csharp
namespace InboxHero.AnalyticsService.Infrastructure.DbContexts;

public sealed class CampaignSnapshotEntityTypeConfiguration
    : IEntityTypeConfiguration<CampaignSnapshot>
{
    public void Configure(EntityTypeBuilder<CampaignSnapshot> builder)
    {
        builder.HasKey(s => s.Id);
        builder.Property(s => s.CampaignName).IsRequired().HasMaxLength(500);
        builder.Property(s => s.FromName).IsRequired().HasMaxLength(200);
        builder.Property(s => s.FromEmail).IsRequired().HasMaxLength(320);
        builder.Property(s => s.Subject).IsRequired().HasMaxLength(1000);
        builder.Property(s => s.SegmentName).IsRequired().HasMaxLength(500);
        builder.Property(s => s.HtmlTemplate).IsRequired();
        builder.Property(s => s.RecipientCount).IsRequired();
        builder.HasIndex(s => new { s.TenantId, s.CampaignId }).IsUnique();
    }
}
```

Create `src/Services/InboxHero.AnalyticsService/Infrastructure/DbContexts/CampaignRecipientEntityTypeConfiguration.cs`:

```csharp
namespace InboxHero.AnalyticsService.Infrastructure.DbContexts;

public sealed class CampaignRecipientEntityTypeConfiguration
    : IEntityTypeConfiguration<CampaignRecipient>
{
    public void Configure(EntityTypeBuilder<CampaignRecipient> builder)
    {
        builder.HasKey(r => r.Id);
        builder.Property(r => r.ContactId).IsRequired();
        builder.Property(r => r.ContactContent).IsRequired().HasColumnType("jsonb");
        builder.Property(r => r.CreatedAt).IsRequired();

        builder.HasIndex(r => new { r.TenantId, r.CampaignId });
        builder.HasIndex(r => new { r.CampaignId, r.ContactId }).IsUnique();
    }
}
```

Add to `AnalyticsDbContext`:

```csharp
public DbSet<CampaignSnapshot> CampaignSnapshots => Set<CampaignSnapshot>();
public DbSet<CampaignRecipient> CampaignRecipients => Set<CampaignRecipient>();
```

#### 10.4 — AnalyticsService: Consume `campaign-events` + Read from Redis

AnalyticsService subscribes to `campaign-events` (same topic as EmailSendingService,
different consumer group). On `CampaignStartedDomainEvent`, it reads from Redis and
persists links, snapshot, and recipients to PostgreSQL.

**Add Redis to AnalyticsService in AppHost:**

```csharp
// In Program.cs (AppHost):
var analyticsService = builder.AddProject<Projects.InboxHero_AnalyticsService>(
        "inboxhero-analyticsservice")
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(analyticsDb)
    .WaitFor(analyticsPostgres)
    .WithReference(redis)           // ← NEW: read campaign data from Redis
    .WaitFor(redis);

// REMOVED: campaignService.WithReference(analyticsService)
// CampaignService no longer needs to know about AnalyticsService
```

**Create the event handler:**

Create `src/Services/InboxHero.AnalyticsService/EventHandlers/CampaignStartedEventHandler.cs`:

```csharp
using System.Text.Json;
using InboxHero.AnalyticsService.Domain;
using InboxHero.AnalyticsService.Infrastructure.DbContexts;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.LinkTracking;
using StackExchange.Redis;

namespace InboxHero.AnalyticsService.EventHandlers;

/// <summary>
/// Consumes CampaignStartedDomainEvent from the campaign-events Kafka topic.
/// Reads campaign data from Redis (same keys used by EmailSendingService)
/// and persists a permanent snapshot to PostgreSQL.
///
/// This handler runs in a different Kafka consumer group than EmailSendingService,
/// so both services process the same event independently.
/// </summary>
public sealed class CampaignStartedEventHandler(
    AnalyticsDbContext db,
    IConnectionMultiplexer redis,
    ILogger<CampaignStartedEventHandler> logger)
    : IRequestHandler<CampaignStartedDomainEvent>
{
    public async Task Handle(CampaignStartedDomainEvent request, CancellationToken cancellationToken)
    {
        var redisDb = redis.GetDatabase();
        var campaignId = request.Id;
        var tenantId = request.TenantId;
        var now = DateTimeOffset.UtcNow;

        // 1. Read campaign metadata from Redis
        var metadataJson = await redisDb.StringGetAsync(request.MetadataCacheKey);
        var metadata = metadataJson.HasValue
            ? JsonSerializer.Deserialize<CachedCampaignMetadata>(metadataJson!)
            : null;

        // 2. Read HTML template from Redis
        var htmlTemplate = (string?)await redisDb.StringGetAsync(request.HtmlTemplateCacheKey);

        // 3. Read extracted links from Redis
        var linksJson = await redisDb.StringGetAsync(request.LinksCacheKey);
        var links = linksJson.HasValue
            ? JsonSerializer.Deserialize<List<ExtractedLink>>(linksJson!)
            : [];

        // 4. Read recipients from Redis (HSCAN, dynamic JSON content)
        var recipientCount = 0;
        var recipientBatch = new List<CampaignRecipient>(1000);
        var server = redis.GetServers().First();
        await foreach (var entry in server.HashScanAsync(request.ContactsCacheKey, pageSize: 500))
        {
            var contact = JsonSerializer.Deserialize<CachedContact>(entry.Value!);
            if (contact is null) continue;

            recipientBatch.Add(new CampaignRecipient
            {
                Id = Guid.CreateVersion7(),
                CampaignId = campaignId,
                TenantId = tenantId,
                ContactId = Guid.Parse(contact.Id),
                ContactContent = entry.Value!,
                CreatedAt = now
            });

            recipientCount++;

            if (recipientBatch.Count >= 1000)
            {
                db.CampaignRecipients.AddRange(recipientBatch);
                await db.SaveChangesAsync(cancellationToken);
                recipientBatch.Clear();
            }
        }

        // 5. Persist campaign links to PostgreSQL
        if (links is { Count: > 0 })
        {
            var campaignLinks = links.Select(l => new CampaignLink
            {
                LinkId = l.LinkId,
                CampaignId = campaignId,
                TenantId = tenantId,
                OriginalUrl = l.OriginalUrl,
                Position = l.Position,
                CreatedAt = now
            }).ToList();

            db.CampaignLinks.AddRange(campaignLinks);
        }

        // 6. Persist campaign snapshot (metadata + template)
        var snapshot = new CampaignSnapshot
        {
            Id = Guid.CreateVersion7(),
            CampaignId = campaignId,
            TenantId = tenantId,
            CampaignName = metadata?.CampaignName ?? string.Empty,
            FromName = metadata?.FromName ?? string.Empty,
            FromEmail = metadata?.FromEmail ?? string.Empty,
            Subject = metadata?.Subject ?? string.Empty,
            SegmentId = metadata?.SegmentId ?? Guid.Empty,
            SegmentName = metadata?.SegmentName ?? string.Empty,
            TemplateId = metadata?.TemplateId ?? Guid.Empty,
            HtmlTemplate = htmlTemplate ?? string.Empty,
            RecipientCount = recipientCount,
            CreatedAt = now
        };

        db.CampaignSnapshots.Add(snapshot);
        if (recipientBatch.Count > 0)
        {
            db.CampaignRecipients.AddRange(recipientBatch);
        }
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Persisted campaign snapshot for CampaignId: {CampaignId} — " +
            "{LinkCount} links, {RecipientCount} recipients",
            campaignId, links?.Count ?? 0, recipientCount);
    }
}
```

> **HSCAN vs HGETALL:**
> - `HGETALL` loads all 100K entries into memory at once — OOM risk
> - `HSCAN` iterates with a cursor in pages of 500 — bounded memory
> - Entries are batched into `campaign_recipients` with `ContactContent` JSON

#### 10.5 — Wire AnalyticsService to Consume `campaign-events`

In `src/Services/InboxHero.AnalyticsService/Program.cs`, add a second `KafkaEventsHandler`
for the `campaign-events` topic (different consumer group):

```csharp
// Existing: analytics-events consumer (for email tracking events)
builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp, TopicNames.AnalyticsEvents));

// NEW: campaign-events consumer (for CampaignStartedDomainEvent → snapshot)
builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, config =>
{
    config.Config.GroupId = "analytics-campaign-snapshot";
});

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp, TopicNames.CampaignEvents));
```

> **Two consumer groups, same service:**
> - `analytics-events-consumer` → processes tracking events (EmailSent, EmailOpened, LinkClicked)
> - `analytics-campaign-snapshot` → processes CampaignStartedDomainEvent → snapshot to PostgreSQL
>
> Each has its own offset tracking. If one falls behind, the other is unaffected.

#### 10.6 — What's Removed

| Removed | Why |
|---------|-----|
| `registerCampaign.proto` | No gRPC between Campaign → Analytics |
| `RegisterCampaignGrpcService.cs` | AnalyticsService reads from Redis instead |
| `StreamCampaignRecipients` gRPC streaming | HSCAN from Redis instead |
| `campaignService.WithReference(analyticsService)` in AppHost | No dependency |
| `RegisterCampaignLinksService` gRPC client in CampaignService | Links read from Redis |
| `AddGrpcClient<RegisterCampaignLinksService>` in CampaignService `Program.cs` | Removed |

> **CampaignService still registers links via gRPC (existing `RegisterCampaignLinksGrpcService`)?**
>
> **No.** With this approach, CampaignService no longer calls AnalyticsService at all.
> The `HtmlLinkExtractor` generates link IDs locally, caches them in Redis, and includes
> the cache key in the `CampaignStartedDomainEvent`. AnalyticsService reads the links
> from Redis and persists them to `campaign_links`. The existing `RegisterCampaignLinksGrpcService`
> and its proto can be removed.

> **Why this is safe for link tracking:**
> - Link IDs are generated by `HtmlLinkExtractor` on the CampaignService side (deterministic)
> - Links are cached in Redis immediately
> - AnalyticsService persists them to PostgreSQL when it processes the event
> - Click redirects only happen **after** emails are sent → after AnalyticsService has processed
>   the event → links are already in `campaign_links`
> - Even if AnalyticsService is slow, emails take minutes to reach recipients — plenty of time

---

### Step 11 — Link Tracking: Extract Links & Cache in Redis

> This step modifies `CampaignStartingDomainEventHandler` in the **CampaignService** project. It happens **before** the HTML template is cached to Redis, so the `EmailSendingService` receives a template with `{{link_N}}` placeholders already in place.
>
> **No gRPC call to AnalyticsService.** Link IDs are generated locally by `HtmlLinkExtractor`,
> cached in Redis, and included in the `CampaignStartedDomainEvent` cache keys.
> AnalyticsService reads them from Redis when it processes the event (Step 10).

#### 10.1 — HTML Link Extractor Utility (AngleSharp)

Add the `AngleSharp` and `Fluid.Core` packages to the shared project:

```xml
<!-- src/Shared/InboxHero.Shared/InboxHero.Shared.csproj -->
<PackageReference Include="AngleSharp" />
<PackageReference Include="Fluid.Core" />
```

> **Why AngleSharp over regex?**
> * Email templates (especially from BeeFree) produce complex HTML with multi-line attributes, HTML entities (`&amp;`), unquoted URLs, and nested quotes. A regex like `href\s*=\s*["'](?<url>[^"']+)["']` silently breaks on these.
> * AngleSharp is a full DOM parser — it handles every edge case the same way a browser does.
> * DOM manipulation (setting `href` directly on the element) is safer than string `.Replace()` which could accidentally match the URL elsewhere in the document.
> * The `EmailTemplateService` already does HTML validation via regex (`ValidHtmlAttribute.cs`) — this is the same class of fragility. AngleSharp in the shared project could eventually replace that too.

Create `src/Shared/InboxHero.Shared/LinkTracking/HtmlLinkExtractor.cs`:

```csharp
using AngleSharp;
using AngleSharp.Html;
using AngleSharp.Html.Parser;

namespace InboxHero.Shared.LinkTracking;

/// <summary>
/// Extracts all anchor href URLs from HTML using AngleSharp DOM parsing
/// and replaces them with trackable Fluid-compatible placeholders.
/// </summary>
public static class HtmlLinkExtractor
{
    private static readonly IHtmlParser Parser = new HtmlParser();

    /// <summary>
    /// Parses <paramref name="html"/> into a DOM, finds all <c>&lt;a href="..."&gt;</c> elements,
    /// replaces each URL with a <c>{{link_N}}</c> Fluid placeholder,
    /// and returns the modified HTML plus the deduplicated link list.
    /// </summary>
    /// <remarks>
    /// Skips mailto:, tel:, and # (anchor) links.
    /// Duplicate URLs are deduplicated — the same URL appearing multiple times
    /// gets the same linkId and the same <c>{{link_N}}</c> placeholder.
    /// Click analytics track unique URLs, not link positions in the HTML.
    /// </remarks>
    public static LinkExtractionResult ExtractAndReplace(string html)
    {
        var document = Parser.ParseDocument(html);
        var anchors = document.QuerySelectorAll("a[href]");

        // Deduplicate by URL — same URL → same linkId, same {{link_N}}
        var urlToLink = new Dictionary<string, ExtractedLink>(StringComparer.OrdinalIgnoreCase);
        var links = new List<ExtractedLink>();

        foreach (var anchor in anchors)
        {
            var href = anchor.GetAttribute("href");
            if (string.IsNullOrWhiteSpace(href))
                continue;

            // Skip non-HTTP links
            if (href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith('#'))
            {
                continue;
            }

            if (!urlToLink.TryGetValue(href, out var existing))
            {
                // First occurrence of this URL — create new linkId and position
                existing = new ExtractedLink(Guid.CreateVersion7(), href, links.Count);
                urlToLink[href] = existing;
                links.Add(existing);
            }

            // All anchors with the same URL get the same {{link_N}} placeholder
            anchor.SetAttribute("href", $"{{{{link_{existing.Position}}}}}");
        }

        // Serialize the modified DOM back to HTML
        using var writer = new StringWriter();
        document.ToHtml(writer, new HtmlMarkupFormatter());
        var modifiedHtml = writer.ToString();

        return new LinkExtractionResult(modifiedHtml, links);
    }
}

public sealed record LinkExtractionResult(
    string ModifiedHtml,
    IReadOnlyList<ExtractedLink> Links);

public sealed record ExtractedLink(
    Guid LinkId,
    string OriginalUrl,
    int Position);
```

> **Key advantages of the AngleSharp approach:**
> * `QuerySelectorAll("a[href]")` — CSS selector, works on any valid HTML structure
> * `GetAttribute("href")` — returns the decoded URL (handles `&amp;` → `&` automatically)
> * `SetAttribute("href", ...)` — modifies only the attribute, not the surrounding HTML
> * `ToHtml()` — serializes back to well-formed HTML, preserving the original structure
> * No regex — no edge-case bugs with quotes, whitespace, or multi-line attributes
> * **URL deduplication** — same URL appearing in header and footer gets one `linkId`, one `{{link_N}}`

#### 11.2 — Update `CampaignStartingDomainEventHandler`

Modify `CacheHtmlTemplate` in `src/Services/InboxHero.CampaignService/EventHandlers/CampaignStartingDomainEventHandler.cs` to:

1. Fetch the HTML template via gRPC (existing)
2. Extract links and replace with `{{link_N}}` Fluid-compatible placeholders (new)
3. Cache the **modified** HTML (with placeholders) in Redis (updated)
4. Cache the extracted links list in Redis (new — needed by EmailSendingService for Fluid rendering)

> **No gRPC proto or client needed.** The `RegisterCampaignLinksService` gRPC client,
> its proto file, and the `AddGrpcClient` registration in `Program.cs` are all removed.
> AnalyticsService reads the links from Redis via the `CampaignStartedDomainEvent`.

Update the handler:

```csharp
private async Task CacheHtmlTemplate(Campaign campaign, TimeSpan ttl, CancellationToken cancellationToken)
{
    var htmlTemplateCacheKey = $"{CacheHtmlTemplateKeyPrefix}:{campaign.TenantId}:{campaign.Id}";
    var linksCacheKey = $"{CachceLinksKeyPrefix}:{campaign.TenantId}:{campaign.Id}";

    // 1. Fetch raw HTML template via gRPC
    var htmlContent = await getHtmlEmailTemplateClient.GetHtmlEmailTemplateAsync(
        new GetHtmlEmailTemplateRequest
        {
            TemplateId = campaign.TemplateId.ToString(),
            TenantId = campaign.TenantId.ToString()
        },
        deadline: DateTime.UtcNow.AddMinutes(2),
        cancellationToken: cancellationToken);

    // 2. Extract links and replace URLs with {{link_N}} Fluid-compatible placeholders
    var (modifiedHtml, extractedLinks) = HtmlLinkExtractor.ExtractAndReplace(htmlContent.HtmlContent);

    // 3. Cache the MODIFIED HTML (with {{link_N}} placeholders) in Redis
    await _redisDb.StringSetAsync(htmlTemplateCacheKey, modifiedHtml, ttl);

    // 4. Cache extracted links in Redis (both EmailSendingService and AnalyticsService read these)
    await _redisDb.StringSetAsync(linksCacheKey, JsonSerializer.Serialize(extractedLinks), ttl);

    logger.LogInformation(
        "Extracted {Count} links and cached template for CampaignId: {CampaignId}",
        extractedLinks.Count, campaign.Id);
}
```

> **Why this works cleanly**: The `HtmlLinkExtractor` pre-generates `linkId` GUIDs and inserts `{{link_0}}`, `{{link_1}}`, etc. as Fluid-compatible placeholders in the HTML. The link list is cached in Redis so both EmailSendingService and AnalyticsService can read it using the keys from `CampaignStartedDomainEvent`.

---

### Step 12 — Link Tracking: Replace Placeholders with Fluid Template Engine

> This step modifies the **EmailSendingService**.

The HTML template cached in Redis now contains Fluid-compatible placeholders:
- `{{FirstName}}`, `{{LastName}}`, etc. — merge fields (already Fluid syntax)
- `{{link_0}}`, `{{link_1}}`, etc. — tracked link placeholders

The `CampaignCoordinatorActor` parses the template **once** with Fluid and reuses the `IFluidTemplate` AST for all contacts. The `EmailSenderActor` renders with per-contact data.

> **BeeFree merge tag format — already Fluid-compatible:**
>
> ```html
> <p>Hello {{FirstName}},</p>
> <p>Your email is {{Email}}</p>
> ```
>
> Fluid uses `{{ variable }}` syntax (spaces optional). BeeFree's `{{FirstName}}` works as-is — **no template changes needed**.

#### 11.1 — Update `TemplateFieldReplacer` (Fluid)

Add `Fluid.Core` to the EmailSendingService:

```xml
<!-- src/Services/InboxHero.EmailSendingService/InboxHero.EmailSendingService.csproj -->
<PackageReference Include="Fluid.Core" />
```

Update `src/Services/InboxHero.EmailSendingService/Infrastructure/TemplateFieldReplacer.cs`:

> **Why Fluid over regex?**
>
> The previous regex approach scanned the **entire 100KB template character-by-character** for every
> contact (100K × scan of 100KB = ~10 GB of character scanning per campaign).
>
> Fluid parses the template into an **immutable AST once**, then renders by walking ~20 nodes per
> contact — no scanning. Literal HTML segments are written directly via `memcpy`, not character-matched.
>
> | | Regex (previous) | Fluid (cached AST) |
> |---|---|---|
> | **Per-campaign cost** | 0 | 1 × parse 100KB → AST |
> | **Per-contact cost** | Scan 100KB | Walk ~20 AST nodes |
> | **100K contacts** | 100K × scan(100KB) | 1 parse + 100K × walk(20 nodes) |
> | **Scales with** | Template **size** | Number of **placeholders** |

```csharp
using Fluid;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.LinkTracking;

namespace InboxHero.EmailSendingService.Infrastructure;

/// <summary>
/// Renders personalized HTML emails using Fluid (Liquid) template engine.
/// The template is parsed ONCE per campaign and reused for all contacts.
/// Also appends the open-tracking pixel.
/// </summary>
public sealed class TemplateFieldReplacer
{
    private static readonly FluidParser Parser = new();

    /// <summary>
    /// Base URL for the AnalyticsService tracking endpoints.
    /// In production, set via configuration. In Aspire, uses service discovery.
    /// </summary>
    public string TrackingBaseUrl { get; set; } = "https://inboxhero-analyticsservice";

    /// <summary>
    /// Parses the HTML template into a reusable Fluid AST.
    /// Call this ONCE per campaign in the coordinator actor.
    /// </summary>
    public IFluidTemplate ParseTemplate(string html)
    {
        if (!Parser.TryParse(html, out var template, out var error))
            throw new InvalidOperationException($"Failed to parse Fluid template: {error}");

        return template;
    }

    /// <summary>
    /// Renders the cached template with per-contact data.
    /// Call this for EACH contact in the sender actor — reuses the parsed AST.
    /// </summary>
    public string Render(
        IFluidTemplate template,
        CachedContact contact,
        Guid campaignId,
        IReadOnlyList<ExtractedLink> links)
    {
        var context = new TemplateContext();

        // Merge fields — {{FirstName}}, {{LastName}}, {{Email}}, {{ContactId}}
        context.SetValue("FirstName", contact.FirstName ?? string.Empty);
        context.SetValue("LastName", contact.LastName ?? string.Empty);
        context.SetValue("Email", contact.Email ?? string.Empty);
        context.SetValue("ContactId", contact.Id ?? string.Empty);

        // Tracked link placeholders — {{link_0}}, {{link_1}}, etc.
        foreach (var link in links)
        {
            var trackingUrl =
                $"{TrackingBaseUrl}/api/t/c/{link.LinkId}?cid={campaignId}&ctid={contact.Id}";
            context.SetValue($"link_{link.Position}", trackingUrl);
        }

        var html = template.Render(context);

        // Append open-tracking pixel before </body> (span-based, no extra copy)
        var trackingPixel =
            $"""<img src="{TrackingBaseUrl}/api/t/o/{campaignId}/{contact.Id}" width="1" height="1" alt="" style="display:none" />""";

        var bodyCloseIndex = html.IndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        if (bodyCloseIndex >= 0)
        {
            return string.Concat(
                html.AsSpan(0, bodyCloseIndex),
                trackingPixel,
                html.AsSpan(bodyCloseIndex));
        }

        return string.Concat(html, trackingPixel);
    }
}
```

> **How Fluid rendering works under the hood (for a 100KB template with 10 placeholders):**
>
> ```
> AST Node 1:  write literal bytes[0..5233]        ← memcpy, no scanning
> AST Node 2:  lookup "FirstName" → "John"         ← dictionary lookup
> AST Node 3:  write literal bytes[5248..12890]    ← memcpy
> AST Node 4:  lookup "link_0" → "https://..."     ← dictionary lookup
> AST Node 5:  write literal bytes[12940..99999]   ← memcpy
> ...walk ~20 nodes total, zero character-by-character scanning
> ```

#### 11.2 — Update `CampaignCoordinatorActor`

The coordinator now:
1. Reads the HTML template from Redis
2. Reads the extracted links from Redis
3. **Parses the template ONCE** with Fluid
4. Stores the `IFluidTemplate` + links in `CampaignProgress`
5. Passes both to each `SendEmail` message

Update `CampaignProgress`:

```csharp
internal sealed class CampaignProgress(
    Guid tenantId, Guid campaignId,
    IFluidTemplate parsedTemplate,
    IReadOnlyList<ExtractedLink> links,
    CachedCampaignMetadata metadata)
{
    public Guid TenantId { get; } = tenantId;
    public Guid CampaignId { get; } = campaignId;
    public IFluidTemplate ParsedTemplate { get; } = parsedTemplate;
    public IReadOnlyList<ExtractedLink> Links { get; } = links;
    public CachedCampaignMetadata Metadata { get; } = metadata;
    public int TotalRecipients { get; set; }
    public int Sent { get; set; }
    public int Failed { get; set; }
    public int InFlight { get; set; }
}
```

Update `HandleStartCampaign`:

```csharp
private async Task HandleStartCampaign(StartCampaignProcessing msg)
{
    var htmlTemplate = await _redis.GetHtmlTemplateAsync(msg.TenantId, msg.CampaignId);
    var metadata = await _redis.GetCampaignMetadataAsync(msg.TenantId, msg.CampaignId);
    var links = await _redis.GetExtractedLinksAsync(msg.TenantId, msg.CampaignId);

    // Parse the Fluid template ONCE — reused for all 100K contacts
    var parsedTemplate = _replacer.ParseTemplate(htmlTemplate!);

    _progress[msg.CampaignId] = new CampaignProgress(
        msg.TenantId, msg.CampaignId, parsedTemplate, links ?? [], metadata!);

    Self.Tell(new ProcessNextBatch(msg.CampaignId));
}
```

Update `SendEmail` message to carry parsed template + links:

```csharp
public sealed record SendEmail(
    Guid CampaignId,
    Guid TenantId,
    CachedContact Contact,
    string FromName,
    string FromEmail,
    string Subject,
    IFluidTemplate ParsedTemplate,
    IReadOnlyList<ExtractedLink> Links);
```

#### 11.3 — Update `EmailSenderActor`

```csharp
// In HandleSendEmail:
var personalizedHtml = _replacer.Render(
    msg.ParsedTemplate, msg.Contact, msg.CampaignId, msg.Links);
```

> The `IFluidTemplate` is an **immutable AST** passed by reference within the local actor pool.
> No serialization overhead — Akka local messages are just object references.
> The same AST is safely shared across all 10 `EmailSenderActor` instances.

---

### Step 13 — End-to-End Link Tracking Flow

```
CampaignStartingDomainEventHandler
  │
  ├── 1. Fetch HTML: <a href="https://example.com">Click here</a>
  ├── 2. Extract links → deduplicate by URL → linkId per unique URL
  ├── 3. Replace in HTML: <a href="{{link_0}}">Click here</a>
  ├── 4. Cache modified HTML in Redis
  ├── 5. Cache extracted links in Redis (position→linkId mapping)
  ├── 6. Cache contacts + metadata in Redis
  └── 7. campaign.Start() → CampaignStartedDomainEvent (with Redis keys)
              │
              ├── outbox → Kafka campaign-events topic
              │
              ├──────────────────────────────────────────────┐
              │                                              │
   EmailSendingService                          AnalyticsService
   (consumer group: email-sending)              (consumer group: analytics-campaign-snapshot)
              │                                              │
   ├── 8. Read template + links from Redis      ├── 8. Read links from Redis → campaign_links
   └── 9. Parse template ONCE with Fluid        ├── 9. Read metadata + template → campaign_snapshots
              │                                  └── 10. HSCAN contacts → campaign_recipients
EmailSenderActor (per contact)                              │
              │                                    (all persisted to PostgreSQL)
   ├── 10. Render(parsedTemplate, contact, links):
   │       - {{FirstName}} → "John"
   │       - {{link_0}} → https://analytics/api/t/c/{linkId}?cid=...&ctid=...
   │       - Append: <img src="https://analytics/api/t/o/{cid}/{ctid}" />
   └── 11. Send via SMTP
              │
Email Recipient
  │
  ├── 12a. Opens email → tracking pixel loads
  │        → GET /api/t/o/{campaignId}/{contactId}
  │        → Kafka → PostgreSQL analytics_events
  │
  └── 12b. Clicks link → redirect
           → GET /api/t/c/{linkId}?cid=...&ctid=...
           → Kafka → PostgreSQL analytics_events
           → 302 redirect to original URL
```

---

## Idempotency Rules

* Every event has a **stable, deterministic `id`** (e.g., `{campaignId}-{contactId}-{eventType}-{timestamp}`).
* PostgreSQL `INSERT ... ON CONFLICT (id) DO NOTHING` silently drops duplicate events on re-ingestion from Kafka.
* Materialized views are **fully derived** from the `analytics_events` table — refreshing always produces the correct result regardless of how many times events were ingested.
* Re-aggregation is trivial: `REFRESH MATERIALIZED VIEW CONCURRENTLY mv_campaign_summaries;`

---

## Error Handling & Retry

| Stage | Strategy |
|-------|----------|
| Kafka consumption | Retry 3× with exponential backoff; on failure, publish to `analytics-events-dlq` |
| PostgreSQL write | Npgsql built-in retry for transient errors; `ON CONFLICT DO NOTHING` prevents constraint violations |
| Materialized view refresh | `MaterializedViewRefreshService` catches exceptions and retries on next interval (30s) |
| Click/open tracking | Fire-and-forget Kafka publish; if PostgreSQL is down, the event still flows through Kafka and will be ingested when the consumer catches up |

---

## Query Patterns for UI

The Angular UI calls the **API Gateway**, which routes to the Analytics Minimal API:

| Endpoint | Description |
|----------|-------------|
| `GET /api/analytics/campaigns/{campaignId}` | Returns `CampaignSummary` (sent, opened, clicks, uniques) |
| `GET /api/analytics/campaigns/{campaignId}/links` | Returns `CampaignLinkSummary[]` per link |

### Tracking Endpoints (Called by Email Recipients)

These are **not** called by the UI — they are embedded in the email HTML.

| Endpoint | Caller | Description |
|----------|--------|-------------|
| `GET /api/t/c/{linkId}?cid={campaignId}&ctid={contactId}` | Recipient's browser (on link click) | Logs `LinkClickedEvent`, returns **302 redirect** to original URL |
| `GET /api/t/o/{campaignId}/{contactId}` | Recipient's email client (on image load) | Logs `EmailOpenedEvent`, returns **1×1 transparent GIF** |

### Internal Service-to-Service (gRPC)

| Service | Method | Caller | Description |
|---------|--------|--------|-------------|
| *(none — event-driven)* | `CampaignStartedDomainEvent` via Kafka | `CampaignStartingDomainEventHandler` | AnalyticsService consumes from `campaign-events` topic, reads links/snapshot/recipients from Redis |

> ⚠️ The UI queries **materialized views** in PostgreSQL, not the raw `analytics_events` table directly.
> ⚠️ Tracking endpoints must be **publicly accessible** (no auth) since they are loaded by email clients and browsers.
> ⚠️ Link registration uses **gRPC** (not HTTP REST), consistent with all other service-to-service calls.

---

## Scaling Considerations

* **Kafka consumer** — Scale horizontally by adding partitions to `email-events` and running multiple service instances (same consumer group).
* **PostgreSQL writes** — `INSERT ... ON CONFLICT DO NOTHING` uses row-level locking; no full table locks. Batch inserts can be added for higher throughput.
* **PostgreSQL reads** — Materialized views are pre-aggregated; dashboard queries hit the view, not the raw events table. Add read replicas for extreme scale.
* **Table partitioning** — Future: partition `analytics_events` by month using PostgreSQL declarative partitioning for faster queries and easier data lifecycle management.
* **Materialized view refresh** — `CONCURRENTLY` ensures reads are never blocked. For sub-second freshness, consider PostgreSQL logical replication or Kafka-based incremental aggregation.

---

## Future Enhancements

* **Table partitioning** — Partition `analytics_events` by month using PostgreSQL declarative partitioning (`PARTITION BY RANGE (timestamp)`)
* Azure Data Explorer (ADX) for advanced time-series analytics
* Power BI DirectQuery integration against the PostgreSQL materialized views
* Per-day / per-hour time series breakdowns via additional materialized views
* Per-segment analytics (join with segmentation service data)
* Sub-second refresh via PostgreSQL logical replication or Kafka-based incremental aggregation
* `EXPLAIN ANALYZE` query profiling for dashboard endpoint optimization
* JSONB columns for extensible event metadata without schema migrations

---

## Design Principles

* Raw events are **immutable and append-only** (PostgreSQL `analytics_events` table)
* Aggregates are **derived and disposable** — `REFRESH MATERIALIZED VIEW` recomputes them from raw events at any time
* Materialized views are optimized for **reads** (dashboards, APIs)
* The `analytics_events` table is optimized for **writes** (event ingestion)
* The UI **never computes aggregates client-side** — always reads from materialized views
* Every service boundary communicates via **Kafka integration events**
* **Polyglot persistence** — CampaignService/SegmentationService use SQL Server; AnalyticsService uses PostgreSQL. Each bounded context owns its database engine.
* Follows the same **DLQ, Aspire registration, and shared naming** patterns as all other InboxHero services

---

## Copilot Instructions

> When generating code for the Analytics Service:
>
> * Target **.NET 10**
> * Use **async/await** everywhere
> * Prefer **record types** for event models
> * Use **dependency injection** (constructor injection via primary constructors)
> * Follow **vertical slice architecture**
> * Ensure **idempotency** at every stage
> * Reference `InboxHero.Shared.Aspire.ResourceNames` and `TopicNames` for all resource names
> * Use `InboxHero.Shared.Kernel` base types where applicable
> * Write clean, **production-ready** code with proper error handling

---

## End Goal

A reliable, scalable analytics pipeline that:

* Consumes events from the existing Kafka `email-events` topic
* **Tracks link clicks** via URL rewriting + redirect endpoints
* **Tracks email opens** via a 1×1 tracking pixel
* Supports millions of events with PostgreSQL table partitioning
* Keeps UI fast with **materialized views** refreshed every 30 seconds
* Preserves full audit history in immutable `analytics_events` rows
* Allows re-aggregation at any time via `REFRESH MATERIALIZED VIEW`
* Uses **one database, one project** — no Cosmos DB, no Azure Functions
* Follows the same Aspire, Kafka, and DDD conventions as every other InboxHero service
