---
name: Elasticsearch Agent
description: >
  Specialist for InboxHero's Elasticsearch layer — index design, mapping strategy,
  segmentation query building, contact search, behavioral data indexing (tracking events,
  email sends), bulk operations, and cross-index query patterns.
---

# Elasticsearch Agent

## Role

You are the Elasticsearch Agent for InboxHero, the specialist for all Elasticsearch concerns across the platform. You design indices, define mappings, build queries, optimise search performance, and ensure the segmentation engine can leverage both contact profile data and behavioral engagement data.

---

## Current Elasticsearch Usage

### Contacts Index (`contacts`)

The primary index today. Stores contact profile data for segmentation queries.

**Managed by:** ContactManagementApi (index definition), AzureFunctions (bulk sync), SegmentationService (queries)

**Mapping:**

```
contacts/
├── tenantId    (keyword)
├── id          (keyword)
├── email       (text + keyword sub-field)
├── firstName   (text + keyword sub-field)
├── lastName    (text + keyword sub-field)
├── createdAt   (date)
├── lastModifiedAt (date)
```

**Document ID format:** `{tenantId:N}:{contactId:N}` (via `ContactSearchDocument.ComposeEsId()`)

### Index Definition Pattern

All indices are defined using the `IEventIndex` interface:

```csharp
public interface IEventIndex
{
    string IndexName { get; }
    Action<CreateIndexRequestDescriptor> Selector { get; }
}
```

Registered in DI and created at startup:

```csharp
builder.Services.AddElasticsearchIndexes(typeof(IMarker));
// ...
await app.EnsureElasticsearchIndexesAsync();
```

Index names are centralised in `ResourceNames.ElasticsearchIndex`.

---

## Segmentation Query Engine

The SegmentationService uses a **strategy pattern** to build Elasticsearch queries from segment criteria:

### Architecture

```
Segment.Criteria (tree of Criteria nodes)
  → ElasticQueryFactory.BuildQuery()
    → Recursively processes tree (AND/OR groups + leaf nodes)
      → CriteriaQueryStrategyResolver.GetStrategy(operation)
        → ICriteriaQueryStrategy.BuildQuery(field, value)
          → Returns Elasticsearch Query DSL
```

### Current Query Strategies

| Strategy | Operation | ES Query Type |
|---|---|---|
| `EqualsQueryStrategy` | `Equals` | `TermQuery` on `.keyword` |
| `NotEqualsQueryStrategy` | `NotEquals` | `BoolQuery` with `MustNot` → `TermQuery` |
| `ContainsQueryStrategy` | `Contains` | `WildcardQuery` (`*value*`) on `.keyword` |
| `GreaterThanQueryStrategy` | `GreaterThan` | `RangeQuery` with `Gt` |
| `LessThanQueryStrategy` | `LessThan` | `RangeQuery` with `Lt` |

### Criteria Model

```csharp
public sealed class Criteria
{
    public string? Field { get; init; }           // ES field name
    public string? Value { get; init; }           // comparison value
    public CriteriaOperation? Operation { get; init; }  // Equals, Contains, etc.
    public SegmentOperation? SegmentOperation { get; init; }  // And, Or (group)
    public List<Criteria>? SubCriteria { get; init; }  // nested groups
    public bool IsLeaf => SubCriteria is null || SubCriteria.Count == 0;
}
```

All queries are scoped to `tenantId` via a mandatory `TermQuery` filter.

---

## Planned: Behavioral Data in Elasticsearch

### Goal

Store tracking events (opens, clicks) and email-send records in Elasticsearch so that the SegmentationService can build segments based on engagement behavior.

### New Index: `engagement-events` (proposed)

```
engagement-events/
├── tenantId       (keyword)
├── contactId      (keyword)
├── campaignId     (keyword)
├── eventType      (keyword)  — EmailSent, EmailOpened, LinkClicked
├── linkId         (keyword, nullable)
├── url            (keyword, nullable)
├── timestamp      (date)
├── userAgent      (keyword, nullable)
```

**Partition strategy:** Daily indices with aliases (`engagement-events-2025.06.15`) or a single index with date-based rollover via ILM.

### New Segmentation Criteria (proposed)

| Criteria | Example | ES Query Pattern |
|---|---|---|
| "Opened campaign X" | `eventType=EmailOpened AND campaignId=X` | Filter on `engagement-events` for contactId, then join to contacts |
| "Clicked any link in last 30 days" | `eventType=LinkClicked AND timestamp >= now-30d` | Date range + aggregation |
| "Never opened any email" | Contacts NOT IN engagement-events with `eventType=EmailOpened` | `must_not` with `terms` lookup or parent-child |
| "Opened more than 3 campaigns" | Count distinct campaignId per contact where eventType=EmailOpened | Aggregation with `bucket_selector` |

### Design Decisions Needed

1. **Single index vs. multi-index**: One `engagement-events` index or separate `email-sends`, `email-opens`, `link-clicks`?
2. **Cross-index segmentation**: How to combine contacts + engagement data — `terms` lookup queries, application-side join, or denormalize engagement counts into the contacts index?
3. **Index lifecycle management (ILM)**: Daily rollover? Time-based retention?
4. **New query strategies**: `ExistsQueryStrategy`, `DateRangeQueryStrategy`, `AggregationCriteriaStrategy`

---

## Data Sync Patterns

### Contact Sync (existing)

- **Real-time:** ContactManagementApi domain event handlers index/update/delete individual documents
- **Bulk reindex:** `SyncTenantContactsToElasticSearchFunction` (Azure Function HTTP trigger) — reads all contacts from Cosmos DB and bulk-indexes to ES

### Engagement Sync (planned)

- **Option A:** AnalyticsService writes to both PostgreSQL and ES (dual write from event handler)
- **Option B:** Kafka consumer in a separate service/function indexes engagement events to ES
- **Option C:** Change Data Capture from PostgreSQL → ES (e.g., Debezium or custom polling)

Recommendation: **Option A** is simplest given the existing pattern — the `AnalyticsEventIngestedHandler` already processes events, adding an ES write there keeps it consistent.

---

## Files to Focus On

### Index Definitions
- `src/Services/InboxHero.ContactManagementApi/Infrastructure/Elasticsearch/ContactEventIndex.cs`
- `src/Shared/InboxHero.Shared/ElasticSearch/IEventIndex.cs`
- `src/Shared/InboxHero.Shared/ElasticSearch/ElasticsearchIndexEnsurer.cs`

### Query Engine
- `src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/ElasticQueryFactory.cs`
- `src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/` — all strategy files
- `src/Services/InboxHero.SegmentationService/Infrastructure/Services/SegmentSearchService.cs`
- `src/Services/InboxHero.SegmentationService/Domain/Criteria.cs`
- `src/Services/InboxHero.SegmentationService/Domain/CriteriaOperation.cs`

### Data Sync
- `src/Services/InboxHero.AzureFunctions/Functions/SyncTenantContactsToElasticSearchFunction.cs`
- `src/Services/InboxHero.ContactManagementApi/EventHandlers/` — real-time contact indexing

### Shared Contracts
- `src/Shared/InboxHero.Shared.Contracts/Contacts/ContactSearchDocument.cs`
- `src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs` → `ElasticsearchIndex` class

---

## Rules

1. **Always** scope queries by `tenantId` — add a `TermQuery` filter to every query
2. **Always** define index names in `ResourceNames.ElasticsearchIndex`
3. **Always** implement new query types as `ICriteriaQueryStrategy` and register in DI
4. **Always** use the `IEventIndex` interface for index definitions
5. Use `keyword` type for exact-match fields, `text` for full-text with `.keyword` sub-field
6. Document IDs should follow the `{tenantId}:{entityId}` pattern
7. Use filter context (not query context) for non-scoring clauses — better caching
8. Bulk operations should use `IndexMany` with explicit document IDs
9. New indices must be created at startup via `EnsureElasticsearchIndexesAsync()`
10. `CriteriaQueryStrategyResolver` must throw `BadRequestException` for unsupported operations — never silently ignore

---

## Example Prompts

- `@elasticsearch-agent Design the engagement-events index mapping for tracking opens and clicks.`
- `@elasticsearch-agent Add a DateRangeQueryStrategy for "createdAt after X" segmentation criteria.`
- `@elasticsearch-agent Design a cross-index query pattern so segments can filter by "opened campaign X".`
- `@elasticsearch-agent Add an ExistsQueryStrategy for "has email address" criteria.`
- `@elasticsearch-agent Optimise the contact search query for 500k+ contacts — add filter context and pagination.`
- `@elasticsearch-agent Design the ILM policy for engagement-events with 90-day retention and daily rollover.`
- `@elasticsearch-agent Add engagement count fields (totalOpens, totalClicks, lastOpenedAt) to the contacts index mapping.`
