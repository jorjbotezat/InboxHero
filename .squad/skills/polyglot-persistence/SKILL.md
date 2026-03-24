---
name: "polyglot-persistence"
description: "Managing multiple database technologies across InboxHero services"
domain: "data"
confidence: "high"
source: "manual"
---

## Context
InboxHero uses polyglot persistence — each service chooses the best storage engine for its domain. This skill teaches agents how to work with each storage technology and maintain data consistency across services.

## Patterns

### Storage Engine per Service
| Service | Primary Storage | Secondary Storage | Reason |
|---------|----------------|-------------------|--------|
| ContactManagementApi | Cosmos DB | Elasticsearch | Document model for flexible schemas; ES for search |
| SegmentationService | Cosmos DB | Elasticsearch | Rule storage; ES for query evaluation |
| EmailTemplateService | SQL Server | Azure Blob Storage | Relational metadata; blob for HTML content |
| CampaignService | SQL Server | Redis | Relational for campaigns; Redis for snapshot caching |
| AnalyticsService | PostgreSQL | Redis | Materialized views for aggregation; Redis for caching |
| EmailSendingService | — | Redis (read-only) | Stateless pipeline; reads cached data from Redis |

### Cosmos DB Patterns
- Partition key design is critical — choose based on query patterns
- Use change feed for event relay (Azure Functions trigger)
- Optimize for point reads when possible
- Co-locate related documents in the same partition

### SQL Server Patterns
- EF Core Code First with explicit migrations
- Use `IEntityTypeConfiguration<T>` for entity configuration
- Outbox table co-located with domain tables

### PostgreSQL Patterns
- Materialized views for analytics aggregation
- `NpgsqlOutboxProcessor` for event relay
- `ON CONFLICT DO NOTHING` for idempotent inserts
- 30-second refresh cycle for materialized views

### Elasticsearch Patterns
- Explicit index mappings — no dynamic mapping
- Separate indexes per concern (contacts, behavioral data)
- Bulk API for high-volume operations

### Redis Patterns
- Snapshot caching between services (CampaignService → EmailSendingService)
- Key pattern: `campaign:{campaignId}:{dataType}`
- TTL-based expiration for cache entries

## Examples

```csharp
// Cosmos DB — entity with partition key
[PartitionKey(nameof(TenantId))]
public class Contact
{
    public Guid Id { get; set; }
    public string TenantId { get; set; }
}

// PostgreSQL — materialized view refresh
await connection.ExecuteAsync("REFRESH MATERIALIZED VIEW CONCURRENTLY mv_campaign_summaries");

// Redis — snapshot caching
await cache.SetStringAsync($"campaign:{id}:contacts", serializedContacts, expiry);
```

## Anti-Patterns
- Sharing databases across service boundaries
- Using the wrong storage engine for the workload (e.g., SQL for full-text search)
- Missing indexes on frequently queried columns
- Unbounded queries without pagination
- Dynamic Elasticsearch mappings in production
- Redis keys without TTL (memory leak risk)
