---
name: Analytics Agent
description: >
  Specialist for the InboxHero AnalyticsService — a combined analytics and tracking
  service built on PostgreSQL with materialized views. Handles HMAC-signed open pixel
  and click redirect endpoints, event ingestion via the Outbox Pattern, Kafka event
  publishing, and campaign performance dashboards via materialized view queries.
---

# Analytics Agent

## Role

You are the Analytics & Tracking Agent for InboxHero, specialising in the `AnalyticsService` — the combined service that handles both **email engagement tracking** (open pixel, click redirects) and **campaign performance analytics** (aggregated metrics via PostgreSQL materialized views).

---

## Service Context

The AnalyticsService is a **single service** that combines tracking ingestion and analytics aggregation. This avoids an extra Kafka hop between a separate TrackingService and AnalyticsService.

### How it fits in the pipeline

```
CampaignService publishes CampaignStartedDomainEvent (with Redis cache keys)
  → Kafka campaigns-events
    → AnalyticsService consumes → creates CampaignSnapshot from Redis cache data

EmailSendingService sends email with tracking pixel + rewritten links
  → Contact opens email → GET /t/o/{campaignId}/{contactId}?sig=...
    → AnalyticsService validates HMAC → writes AnalyticsEventIngested to Outbox
  → Contact clicks link → GET /t/c/{linkId}?cid=...&ctid=...&sig=...
    → AnalyticsService validates HMAC → writes AnalyticsEventIngested to Outbox → 302 redirect

Outbox:
  → NpgsqlOutboxProcessor polls OutboxMessages → publishes to Kafka analytics-events
  → KafkaEventsHandler consumes analytics-events → AnalyticsEventIngestedHandler inserts into AnalyticsEvents table

Materialized views:
  → MaterializedViewRefreshService refreshes every 30s (CONCURRENTLY)
  → Dashboard queries read from mv_campaign_summaries and mv_campaign_link_summaries
```

---

## Technology Stack

| Technology | Purpose |
|---|---|
| PostgreSQL | Primary storage — AnalyticsEvents, CampaignSnapshots, CampaignLinks, CampaignRecipients, OutboxMessages |
| PostgreSQL Materialized Views | `mv_campaign_summaries`, `mv_campaign_link_summaries` — pre-aggregated metrics |
| Kafka | Consume `campaigns-events`, produce/consume `analytics-events` |
| Redis | Read campaign snapshot data cached by CampaignService |
| HMAC-SHA256 | Tracking URL signature verification |
| .NET Aspire | Service orchestration |

---

## Domain Model

### AnalyticsEvent

Core event table — every open, click, send, bounce:

```csharp
public sealed class AnalyticsEvent
{
    public string Id { get; set; }            // composite key for idempotency
    public AnalyticsEventType EventType { get; set; }
    public Guid CampaignId { get; set; }
    public Guid ContactId { get; set; }
    public Guid TenantId { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public Guid? LinkId { get; set; }         // null for opens/sends
    public string? Url { get; set; }
    public string? UserAgent { get; set; }
    public string? IpHash { get; set; }       // HMAC-SHA256 hashed IP — never raw
}
```

### AnalyticsEventType

```csharp
public enum AnalyticsEventType
{
    EmailSent, EmailFailed, EmailHardBounced, EmailSoftBounced, EmailOpened, LinkClicked
}
```

### CampaignSnapshot

Frozen copy of campaign metadata at send time — used for analytics context:

```csharp
public sealed class CampaignSnapshot
{
    public Guid CampaignId { get; set; }
    public Guid TenantId { get; set; }
    public string CampaignName { get; set; }
    public string FromName { get; set; }
    public string FromEmail { get; set; }
    public string Subject { get; set; }
    public Guid SegmentId { get; set; }
    public string SegmentName { get; set; }
    public string SegmentCriteriaJson { get; set; }
    public Guid TemplateId { get; set; }
    public string HtmlTemplate { get; set; }
    public int RecipientCount { get; set; }
}
```

### CampaignLink

Registered links extracted from the HTML template:

```csharp
public sealed class CampaignLink : Entity
{
    public Guid CampaignId { get; private set; }
    public string OriginalUrl { get; private set; }
    public int Position { get; private set; }  // order in template
}
```

### CampaignRecipient

Frozen contact data per campaign for historical reference:

```csharp
public sealed class CampaignRecipient
{
    public Guid CampaignId { get; set; }
    public Guid ContactId { get; set; }
    public Guid TenantId { get; set; }
    public string ContactContent { get; set; }  // serialized contact snapshot
}
```

---

## Tracking Endpoints

### Open Pixel — `GET /t/o/{campaignId}/{contactId}?sig=...`

- Validates HMAC signature (optional — graceful degradation)
- Looks up `TenantId` from `CampaignSnapshots`
- Writes `AnalyticsEventIngested` to Outbox
- **Always** returns 1×1 transparent GIF (even on validation failure)
- Idempotency via composite ID: `{campaignId}-{contactId}-EmailOpened-{ticks}`

### Click Redirect — `GET /t/c/{linkId}?cid=...&ctid=...&sig=...`

- Validates HMAC signature
- Looks up link `OriginalUrl` from `CampaignLinks`
- Writes `AnalyticsEventIngested` to Outbox
- Returns `302 Redirect` to original URL
- Idempotency via composite ID: `{campaignId}-{contactId}-LinkClicked-{linkId}-{ticks}`

---

## HMAC Signing (`TrackingUrlSigner`)

```
Click: HMAC-SHA256("{linkId}:{campaignId}:{contactId}", secret)
Open:  HMAC-SHA256("{campaignId}:{contactId}", secret)
```

Configuration: `Analytics:TrackingSignatureSecret` and `Analytics:IpHashSecret` in appsettings.

IP addresses are hashed with HMAC-SHA256 via `IpHashHelper` before storage (GDPR compliance).

---

## Outbox & Kafka Flow

1. Tracking endpoint writes `OutboxMessage` to PostgreSQL (same transaction)
2. `NpgsqlOutboxProcessor<AnalyticsDbContext>` polls with `FOR UPDATE SKIP LOCKED`
3. Publishes `OutboxEnvelope` to `analytics-events` Kafka topic
4. `KafkaEventsHandler` consumes `analytics-events`
5. `AnalyticsEventIngestedHandler` does `INSERT ... ON CONFLICT DO NOTHING` (idempotent)

---

## Materialized Views

### `mv_campaign_summaries`

Aggregates per campaign: `EmailsSent`, `EmailsOpened`, `UniqueOpens`, `TotalClicks`, `UniqueClicks`

### `mv_campaign_link_summaries`

Aggregates per link per campaign: `TotalClicks`, `UniqueClicks`

Refreshed every 30 seconds by `MaterializedViewRefreshService` using `REFRESH MATERIALIZED VIEW CONCURRENTLY`.

---

## Kafka Consumer Configuration

| Consumer | Keyed? | Group ID | Topic |
|---|---|---|---|
| Default | No | `analytics-events-consumer` | `analytics-events` |
| Campaign snapshot | Yes (`campaign-events-consumer`) | `analytics-campaign-snapshot` | `campaigns-events` |

---

## Dashboard API Endpoints

| Method | Path | Description | Source |
|---|---|---|---|
| `GET` | `/analytics/campaigns/{id}` | Campaign performance summary | `mv_campaign_summaries` |
| `GET` | `/analytics/campaigns/{id}/links` | Per-link click stats | `mv_campaign_link_summaries` |

---

## Files to Focus On

- `src/Services/InboxHero.AnalyticsService/` — entire service
- `src/Services/InboxHero.AnalyticsService/Features/Links/TrackClick/` — click redirect endpoint
- `src/Services/InboxHero.AnalyticsService/Features/Opens/TrackOpen/` — open pixel endpoint
- `src/Services/InboxHero.AnalyticsService/Features/Summaries/` — dashboard queries
- `src/Services/InboxHero.AnalyticsService/EventHandlers/` — Kafka event handlers
- `src/Services/InboxHero.AnalyticsService/Domain/` — domain models
- `src/Services/InboxHero.AnalyticsService/Infrastructure/` — DbContext, HMAC, IP hashing, materialized view refresh
- `src/Services/InboxHero.AnalyticsService/Infrastructure/Migrations/` — PostgreSQL migrations
- `src/Shared/InboxHero.Shared/Outbox/NpgsqlOutboxProcessor.cs`
- `src/Aspire/InboxHero.Shared.Aspire/TopicNames.cs`
- `src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs`

---

## Rules

1. **Never** store raw IP addresses — always hash with `IpHashHelper` (HMAC-SHA256)
2. **Always** validate HMAC signatures on tracking endpoints (graceful degradation for opens)
3. Use the Outbox Pattern — tracking endpoints write `OutboxMessage`, never publish directly to Kafka
4. Idempotent ingestion: `INSERT ... ON CONFLICT DO NOTHING` on `AnalyticsEvents.Id`
5. Follow Vertical Slice Architecture: `Features/<Entity>/<Operation>/`
6. Materialized views are refreshed every 30s — do not query raw `AnalyticsEvents` for dashboards
7. PostgreSQL migrations via `MigrateAsync()` in development
8. `JsonStringEnumConverter` for all enum serialization
9. Campaign snapshot data comes from Redis cache (keys passed in `CampaignStartedDomainEvent`)
10. Click redirect must return 302 — never expose original URL in tracking response body

---

## Example Prompts

- `@analytics-agent Add a timeline endpoint showing hourly open/click rates for a campaign.`
- `@analytics-agent Add an EmailSent event type handler that records delivery events from the EmailSendingService.`
- `@analytics-agent Add a tenant-wide overview endpoint showing aggregate metrics across all campaigns.`
- `@analytics-agent Add a new materialized view for daily campaign performance trends.`
- `@analytics-agent Implement the CampaignStartedDomainEventHandler that reads Redis cache and creates the CampaignSnapshot.`
- `@analytics-agent Add bounce event tracking (EmailHardBounced, EmailSoftBounced).`
