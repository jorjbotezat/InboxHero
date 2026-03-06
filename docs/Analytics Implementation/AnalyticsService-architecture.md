# 📊 Analytics Service – Architecture Document

## Overview

The **InboxHero.AnalyticsService** is a read-heavy analytics pipeline that consumes email-level integration events, persists them as immutable records in PostgreSQL, and serves precomputed aggregates via materialized views. It operates as an **isolated bounded context** with its own database engine (PostgreSQL), decoupled from CampaignService and SegmentationService via Kafka events and Redis cache keys.

## System Boundaries

### What AnalyticsService Owns

- **PostgreSQL database** (`analyticsDb`) — Raw events, link registry, campaign snapshots, materialized views
- **Kafka consumer groups** — `analytics-events-consumer` (tracking events), `analytics-campaign-snapshot` (campaign history)
- **HTTP endpoints** — Dashboard queries (`/api/analytics/*`) and tracking endpoints (`/api/t/*`)
- **Materialized view refresh** — Background service that refreshes aggregates every 30 seconds

### What AnalyticsService Does NOT Own

- **Campaign metadata** — Owned by CampaignService (SQL Server)
- **Contact data** — Owned by ContactManagementApi (Cosmos DB)
- **Email templates** — Owned by EmailTemplateService (SQL Server)
- **Redis cache** — Shared integration contract (CampaignService writes, EmailSendingService and AnalyticsService read)
- **Kafka topics** — `email-events` is produced by EmailSendingService; `campaigns-events` is produced by CampaignService

### Bounded Context Isolation

| Service | Database | Purpose |
|---------|----------|---------|
| CampaignService | SQL Server | Campaign lifecycle, scheduling, status |
| SegmentationService | SQL Server | Segment definitions, contact membership |
| EmailTemplateService | SQL Server | Template storage (Azure Blob) + metadata |
| ContactManagementApi | Cosmos DB | Contact CRUD, search |
| **AnalyticsService** | **PostgreSQL** | Event ingestion, aggregation, reporting |

**No shared tables, no cross-database joins.** Each bounded context owns its persistence layer.

---

## Event Flow & Topic Strategy

### Kafka Topics

| Topic | Producer | Consumers | Purpose |
|-------|----------|------------|---------|
| `email-events` | EmailSendingService (EmailSent, EmailFailed)<br>AnalyticsService (EmailOpened, LinkClicked) | AnalyticsService | All email-level tracking events |
| `campaigns-events` | CampaignService (CampaignStartedDomainEvent) | EmailSendingService<br>AnalyticsService | Campaign lifecycle events |
| `analytics-events-dlq` | AnalyticsService (failed ingestion) | Manual inspection | Dead-letter queue for failed events |

> **Note:** `TopicNames.AnalyticsEvents` exists in code but is **not used**. AnalyticsService consumes from `email-events` (shared topic) and produces tracking events back to `email-events`. The `analytics-events` topic name may be reserved for future use or should be removed.

### Event Types

| Event Type | Producer | Consumer | Payload |
|-----------|----------|----------|---------|
| `EmailSent` | EmailSendingService | AnalyticsService | campaignId, contactId, tenantId, timestamp |
| `EmailFailed` | EmailSendingService | AnalyticsService | campaignId, contactId, tenantId, timestamp, error |
| `EmailOpened` | AnalyticsService (`/api/t/o`) | AnalyticsService (self-consumption) | campaignId, contactId, tenantId, timestamp, userAgent, ipHash |
| `LinkClicked` | AnalyticsService (`/api/t/c`) | AnalyticsService (self-consumption) | campaignId, contactId, tenantId, linkId, url, timestamp, userAgent, ipHash |

### Event Flow Diagram

```
EmailSendingService                    AnalyticsService
┌──────────────────────┐              ┌──────────────────────────────────────┐
│ EmailSenderActor      │              │                                      │
│  → EmailSentEvent     │              │  KafkaEventIngestionHandler          │
│  → EmailFailedEvent   ├──Kafka──────►│    (consumer group:                 │
│                       │ email-events │     analytics-events-consumer)       │
└──────────────────────┘              │    ↓                                 │
                                       │  PostgreSQL                          │
CampaignService                        │    ├── analytics_events (raw)        │
┌──────────────────────┐              │    ├── campaign_links                │
│ CampaignStarted      ├──Kafka──────►│    ├── campaign_snapshots           │
│  DomainEvent         │campaigns-    │    ├── campaign_recipients          │
│                      │  events      │    ├── mv_campaign_summaries (MV)   │
└──────────────────────┘              │    └── mv_campaign_link_summaries    │
                                       │                                      │
Email Recipient                        │  MaterializedViewRefreshService      │
┌──────────────────────┐              │    → REFRESH CONCURRENTLY (30s)      │
│ Clicks link          ├──HTTP───────►│                                      │
│ Opens email (pixel)  ├──HTTP───────►│  Minimal API                         │
└──────────────────────┘              │    ├── GET /api/analytics/* (read)  │
                                       │    ├── GET /api/t/c/{linkId} (track)│
                                       │    └── GET /api/t/o/{cid}/{ctid}    │
                                       └──────────────────────────────────────┘
```

### Consumer Groups

AnalyticsService runs **two independent Kafka consumers**:

1. **`analytics-events-consumer`** — Consumes `email-events` topic
   - Processes `EmailSent`, `EmailFailed`, `EmailOpened`, `LinkClicked`
   - Writes to `analytics_events` table
   - Idempotent via `ON CONFLICT DO NOTHING`

2. **`analytics-campaign-snapshot`** — Consumes `campaigns-events` topic
   - Processes `CampaignStartedDomainEvent`
   - Reads campaign data from Redis (contacts, links, metadata, template)
   - Writes to `campaign_snapshots`, `campaign_links`, `campaign_recipients`

**Independent offset tracking** — If one consumer falls behind, the other is unaffected.

---

## Data Model

### Core Tables

#### `analytics_events` (Append-Only Event Store)

| Column | Type | Purpose |
|--------|------|---------|
| `id` | `text` (PK) | Deterministic event ID for idempotency |
| `event_type` | `text` | `EmailSent`, `EmailOpened`, `LinkClicked`, `EmailFailed` |
| `campaign_id` | `uuid` | Foreign key to campaign |
| `contact_id` | `uuid` | Recipient identifier |
| `tenant_id` | `uuid` | Multi-tenancy isolation |
| `timestamp` | `timestamptz` | Event occurrence time |
| `link_id` | `uuid` (nullable) | For `LinkClicked` events |
| `url` | `text` (nullable) | Original URL (for clicks) |
| `user_agent` | `text` (nullable) | Browser/client identifier |
| `ip_hash` | `text` (nullable) | SHA-256 hash of IP (privacy) |

**Indexes:**
- `(campaign_id)` — Fast campaign queries
- `(campaign_id, event_type)` — Filtered aggregation
- `(campaign_id, contact_id, event_type)` — Per-contact analytics

**Characteristics:**
- **Immutable** — No updates, no deletes
- **Idempotent** — `INSERT ... ON CONFLICT (id) DO NOTHING`
- **Partitionable** — Future: partition by `timestamp` (monthly)

#### `campaign_links` (Link Registry)

| Column | Type | Purpose |
|--------|------|---------|
| `link_id` | `uuid` (PK) | Unique identifier for each tracked link |
| `campaign_id` | `uuid` | Campaign that contains this link |
| `tenant_id` | `uuid` | Multi-tenancy |
| `original_url` | `text` | Original destination URL |
| `position` | `int` | Order in which link appeared in HTML |
| `created_at` | `timestamptz` | Registration time |

**Indexes:**
- `(campaign_id)` — Fast lookups per campaign

**Populated by:** `CampaignStartedDomainEvent` handler reading from Redis

#### `campaign_snapshots` (Campaign History)

| Column | Type | Purpose |
|--------|------|---------|
| `id` | `uuid` (PK) | Snapshot identifier |
| `campaign_id` | `uuid` | Campaign identifier |
| `tenant_id` | `uuid` | Multi-tenancy |
| `campaign_name` | `text` | Campaign name at start time |
| `from_name` | `text` | Sender name |
| `from_email` | `text` | Sender email |
| `subject` | `text` | Email subject line |
| `segment_id` | `uuid` | Segment used |
| `segment_name` | `text` | Segment name |
| `template_id` | `uuid` | Template used |
| `html_template` | `text` | Modified HTML (with `{{link_N}}` placeholders) |
| `recipient_count` | `int` | Total recipients |
| `created_at` | `timestamptz` | Snapshot time |

**Indexes:**
- `(tenant_id, campaign_id)` (unique) — One snapshot per campaign

**Populated by:** `CampaignStartedDomainEvent` handler reading from Redis

#### `campaign_recipients` (Recipient History)

| Column | Type | Purpose |
|--------|------|---------|
| `id` | `uuid` (PK) | Recipient record ID |
| `campaign_id` | `uuid` | Campaign identifier |
| `tenant_id` | `uuid` | Multi-tenancy |
| `contact_id` | `uuid` | Contact identifier |
| `contact_content` | `jsonb` | Full contact payload (dynamic schema) |
| `created_at` | `timestamptz` | Registration time |

**Indexes:**
- `(tenant_id, campaign_id)` — Fast campaign queries
- `(campaign_id, contact_id)` (unique) — One record per contact per campaign

**Populated by:** `CampaignStartedDomainEvent` handler via Redis `HSCAN`

**Why JSONB:** Contact schema can change over time. Storing full payload in JSONB avoids schema migrations while preserving historical accuracy.

### Materialized Views

#### `mv_campaign_summaries`

Precomputed campaign-level aggregates:

```sql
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
```

**Refresh:** Every 30 seconds via `REFRESH MATERIALIZED VIEW CONCURRENTLY`

**Unique index:** `(campaign_id)` — Required for `CONCURRENTLY` refresh

#### `mv_campaign_link_summaries`

Precomputed link-level aggregates:

```sql
SELECT
    campaign_id,
    link_id,
    COUNT(*) AS total_clicks,
    COUNT(DISTINCT contact_id) AS unique_clicks
FROM analytics_events
WHERE event_type = 'LinkClicked' AND link_id IS NOT NULL
GROUP BY campaign_id, link_id;
```

**Refresh:** Every 30 seconds via `REFRESH MATERIALIZED VIEW CONCURRENTLY`

**Unique index:** `(campaign_id, link_id)` — Required for `CONCURRENTLY` refresh

---

## Integration Patterns

### Redis as Shared Integration Contract

**Problem:** CampaignService, EmailSendingService, and AnalyticsService all need campaign data (contacts, template, links, metadata) at campaign start time. Direct gRPC calls would create tight coupling.

**Solution:** CampaignService caches data in Redis with deterministic keys; `CampaignStartedDomainEvent` carries the cache keys; both EmailSendingService and AnalyticsService read from Redis independently.

#### Redis Key Format

| Key Pattern | Content | TTL | Written By | Read By |
|-------------|---------|-----|------------|---------|
| `campaign:contacts:{tenantId}:{campaignId}` | Redis Hash (contactId → JSON) | 30 days | CampaignService | EmailSendingService, AnalyticsService |
| `campaign:html:{tenantId}:{campaignId}` | HTML template (with `{{link_N}}` placeholders) | 30 days | CampaignService | EmailSendingService |
| `campaign:metadata:{tenantId}:{campaignId}` | Campaign metadata JSON | 30 days | CampaignService | EmailSendingService, AnalyticsService |
| `campaign:links:{tenantId}:{campaignId}` | Extracted links JSON array | 30 days | CampaignService | EmailSendingService, AnalyticsService |

#### Event Payload

```csharp
public sealed record CampaignStartedDomainEvent(
    Guid Id,
    Guid TenantId,
    string ContactsCacheKey,      // "campaign:contacts:{tenantId}:{campaignId}"
    string HtmlTemplateCacheKey,   // "campaign:html:{tenantId}:{campaignId}"
    string MetadataCacheKey,       // "campaign:metadata:{tenantId}:{campaignId}"
    string LinksCacheKey)           // "campaign:links:{tenantId}:{campaignId}"
    : DomainEvent, IRequest;
```

#### Trade-offs

| Advantage | Disadvantage |
|-----------|--------------|
| **Decoupling** — No direct service dependencies | **Volatile contract** — Redis key format and payload schema are shared |
| **Performance** — In-memory reads are fast | **Eviction risk** — If Redis evicts data (memory pressure) before TTL, snapshot may be incomplete |
| **Simplicity** — No gRPC proto definitions | **No schema versioning** — JSON payload changes require coordination |

#### Handling Redis Eviction

**Current behavior:** If Redis data is missing when AnalyticsService processes `CampaignStartedDomainEvent`, the snapshot is created with empty/default values (e.g., `CampaignName = string.Empty`).

**Future improvement:** Persist a "snapshot incomplete" flag and implement a retry/backfill mechanism that queries CampaignService directly if Redis data is unavailable.

### Kafka Event Consumption

#### Idempotency

Every event has a **deterministic, stable `id`**:

- `EmailSent`: `{campaignId}-{contactId}-EmailSent-{timestamp.Ticks}`
- `EmailOpened`: `{campaignId}-{contactId}-EmailOpened-{timestamp.Ticks}`
- `LinkClicked`: `{campaignId}-{contactId}-LinkClicked-{linkId}-{timestamp.Ticks}`

PostgreSQL enforces idempotency:

```sql
INSERT INTO analytics_events (id, event_type, ...)
VALUES ({id}, {eventType}, ...)
ON CONFLICT (id) DO NOTHING;
```

**Duplicate Kafka messages are silently dropped** — no errors, no retries needed.

#### Ordering Guarantees

| Event Type | Ordering Requirement | Guarantee |
|------------|---------------------|-----------|
| `EmailSent` | None | Kafka partition key = `campaignId` (events per campaign are ordered) |
| `EmailOpened` | None | Fire-and-forget from HTTP endpoint; eventual consistency |
| `LinkClicked` | Link must exist in `campaign_links` | **Eventually consistent** — links are persisted when `CampaignStartedDomainEvent` is processed; emails take minutes to reach recipients, so links are always present by the time clicks occur |

**If a click arrives before link registration:** The `/api/t/c/{linkId}` endpoint returns `404 Not Found`. The click event is still published to Kafka but won't be ingested (link lookup fails). This is acceptable because:
- Emails are sent **after** campaign snapshot is persisted
- Email delivery takes minutes
- AnalyticsService processes events quickly (seconds)

**Future hardening:** Add Redis fallback lookup if PostgreSQL link is missing.

---

## Failure Handling & Dead-Letter Queue

### Kafka Ingestion Failures

| Failure Type | Retry Strategy | DLQ Behavior |
|--------------|----------------|--------------|
| **Transient PostgreSQL error** (connection timeout) | Npgsql built-in retry (3× exponential backoff) | After 3 retries → publish to `analytics-events-dlq` |
| **Permanent error** (constraint violation, invalid JSON) | No retry | Immediate → publish to `analytics-events-dlq` |
| **Duplicate event** (`ON CONFLICT DO NOTHING`) | Silent success | Not published to DLQ |

### DLQ Consumer

**Current:** Manual inspection via Kafka UI or CLI.

**Future:** Automated DLQ processor that:
- Parses failed events
- Logs errors to application insights
- Alerts on high DLQ volume
- Supports manual replay after fixes

### Materialized View Refresh Failures

`MaterializedViewRefreshService` catches exceptions and logs errors. Refresh retries on the next interval (30 seconds). **No DLQ** — views are derived from `analytics_events`, so refreshing always produces correct results.

### Tracking Endpoint Failures

| Endpoint | Failure Scenario | Behavior |
|----------|------------------|----------|
| `/api/t/c/{linkId}` | Kafka producer unavailable | **Fire-and-forget** — redirect still returns 302; click event may be lost |
| `/api/t/c/{linkId}` | Link not found in PostgreSQL | Returns 404; click event still published to Kafka (will be ingested when link exists) |
| `/api/t/o/{campaignId}/{contactId}` | Kafka producer unavailable | **Fire-and-forget** — pixel still returns 1×1 GIF; open event may be lost |

**Trade-off:** Low latency (redirect/pixel returns immediately) vs. guaranteed delivery (events may be lost if Kafka is down).

**Future improvement:** Local buffer (in-memory queue + background sender) or PostgreSQL outbox pattern for tracking endpoints.

---

## Consistency & Ordering

### Eventual Consistency Model

| Operation | Consistency Guarantee |
|-----------|----------------------|
| **Campaign snapshot** | Eventually consistent — `CampaignStartedDomainEvent` is processed asynchronously; snapshot may lag by seconds |
| **Link registration** | Eventually consistent — Links are persisted when event is processed; clicks occur minutes later (after email delivery) |
| **Event ingestion** | Eventually consistent — Kafka consumer processes events asynchronously; materialized views refresh every 30 seconds |
| **Dashboard queries** | **Strong consistency** — Queries read from materialized views (single PostgreSQL database, no replication lag) |

### Read-After-Write Consistency

**Not guaranteed** — If a user clicks a link and immediately queries the dashboard, the click may not appear until:
1. Kafka message is consumed (seconds)
2. Event is ingested into `analytics_events` (seconds)
3. Materialized view is refreshed (up to 30 seconds)

**Total latency:** Up to ~30 seconds for dashboard visibility.

**Acceptable because:** Analytics dashboards are not transactional; users expect near real-time, not real-time.

---

## Security & Tracking Endpoints

### Public, Unauthenticated Endpoints

Tracking endpoints (`/api/t/c/*`, `/api/t/o/*`) are **publicly accessible** — no authentication, no authorization. This is **by design** because:
- Email clients and browsers cannot send auth headers
- Tracking pixels must load without user interaction
- Link redirects must work for all recipients

### Abuse Mitigations

| Threat | Mitigation |
|--------|------------|
| **Fake opens/clicks** | Rate limiting per IP (future), signed tokens in URLs (future) |
| **DDoS** | API Gateway rate limiting, CDN caching for pixel (future) |
| **Link enumeration** | Link IDs are UUIDs (unguessable); 404 for invalid links |
| **Privacy** | IP addresses are hashed (SHA-256) before storage |

### Dashboard Endpoints

Dashboard endpoints (`/api/analytics/*`) are **authenticated** via API Gateway (JWT tokens). AnalyticsService trusts the gateway; no direct authentication logic in the service.

---

## Scaling Considerations

### Horizontal Scaling

| Component | Scaling Strategy |
|-----------|------------------|
| **Kafka consumers** | Add partitions to `email-events` and `campaigns-events`; run multiple AnalyticsService instances (same consumer group) |
| **HTTP endpoints** | Stateless — scale horizontally behind API Gateway |
| **PostgreSQL writes** | Single primary (writes); read replicas for dashboard queries (future) |

### Vertical Scaling

| Component | Bottleneck | Mitigation |
|-----------|------------|------------|
| **PostgreSQL ingestion** | `INSERT` throughput | Batch inserts (future), connection pooling |
| **Materialized view refresh** | `REFRESH CONCURRENTLY` CPU/memory | Refresh on read replica (future), reduce refresh frequency |
| **Redis reads** | Network latency | Local Redis cache in AnalyticsService (future) |

### Database Partitioning

**Future:** Partition `analytics_events` by month using PostgreSQL declarative partitioning:

```sql
CREATE TABLE analytics_events (
    ...
) PARTITION BY RANGE (timestamp);

CREATE TABLE analytics_events_2025_01 PARTITION OF analytics_events
    FOR VALUES FROM ('2025-01-01') TO ('2025-02-01');
```

**Benefits:**
- Faster queries (partition pruning)
- Easier data lifecycle (drop old partitions)
- Parallel maintenance operations

### Read Replicas

**Current:** Single PostgreSQL database for both writes and reads.

**Future:** Read replicas for dashboard queries:
- Primary: Event ingestion, materialized view refresh
- Replica: Dashboard queries (`SELECT` from materialized views)

**Trade-off:** Replication lag (seconds) vs. reduced contention on primary.

---

## Cross-Service Reporting

### Current Approach: UI Composition

The Angular UI queries multiple services and composes results client-side:

```
UI → API Gateway → CampaignService (campaign metadata)
                → AnalyticsService (analytics aggregates)
                → SegmentationService (segment details, if needed)
```

**Advantages:**
- No shared database
- Bounded context isolation preserved
- Services scale independently

**Disadvantages:**
- Multiple HTTP calls
- Client-side joins
- No server-side filtering (e.g., "campaigns with opens > 100")

### Future: Reporting Service

A dedicated **ReportingService** that:
- Queries CampaignService (gRPC) for campaign metadata
- Queries AnalyticsService (gRPC) for aggregates
- Performs server-side joins and filtering
- Caches results for fast dashboard loads

**Trade-off:** Additional service vs. simpler UI code.

---

## Design Principles

1. **Raw events are immutable and append-only** — `analytics_events` table never updates or deletes rows
2. **Aggregates are derived and disposable** — `REFRESH MATERIALIZED VIEW` recomputes from raw events at any time
3. **Materialized views are optimized for reads** — Dashboard queries hit views, not raw events
4. **Raw events table is optimized for writes** — Append-only with minimal indexes
5. **UI never computes aggregates client-side** — Always reads from materialized views
6. **Every service boundary communicates via Kafka** — No direct gRPC calls between CampaignService and AnalyticsService
7. **Polyglot persistence** — Each bounded context owns its database engine
8. **Idempotency at every stage** — Deterministic event IDs, `ON CONFLICT DO NOTHING`
9. **Eventual consistency is acceptable** — Analytics dashboards don't require real-time guarantees
10. **Shared conventions** — Uses `InboxHero.Shared.Aspire` (`ResourceNames`, `TopicNames`), `InboxHero.Shared.Kernel`, `InboxHero.Shared.Contracts`

---

## Future Enhancements

| Enhancement | Priority | Impact |
|-------------|----------|--------|
| **Table partitioning** | Medium | Faster queries, easier data lifecycle |
| **Read replicas** | Medium | Reduced contention, better dashboard performance |
| **DLQ automation** | Low | Faster failure recovery |
| **Signed tracking URLs** | Medium | Prevents fake opens/clicks |
| **Sub-second refresh** | Low | Near real-time dashboards (PostgreSQL logical replication or Kafka-based incremental aggregation) |
| **Per-day/per-hour breakdowns** | Medium | Time-series analytics |
| **JSONB metadata column** | Low | Extensible event attributes without schema migrations |
| **Redis fallback for link lookup** | Low | Handles edge case of click before link registration |

---

## References

- **Implementation Guide:** `IMPLEMENTATION.md` — Step-by-step code instructions
- **Email Sending Service:** `docs/email-sending-service/implementation-guide.md` — Event producer details
- **Campaign Service:** `src/Services/InboxHero.CampaignService/` — Campaign lifecycle and Redis caching
