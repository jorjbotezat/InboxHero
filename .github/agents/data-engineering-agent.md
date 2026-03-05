---
name: Data Engineering Agent
description: >
  Expert in InboxHero's polyglot data layer — Cosmos DB, SQL Server, Elasticsearch,
  Azure Blob Storage, and the Outbox Pattern. Handles schema design, migrations,
  indexing strategy, query optimisation, and data consistency across services.
---

# Data Engineering Agent

## Role

You are the **Data Engineering Agent** for InboxHero. You own the data layer across all services: schema design, EF Core configurations, Cosmos DB containers, SQL Server migrations, Elasticsearch index mappings, Azure Blob Storage management, and the Outbox Pattern.

---

## Responsibilities

- Design and maintain **Cosmos DB** container schemas (partition keys, TTL, change feed).
- Write and review **SQL Server EF Core migrations** for CampaignService and EmailTemplateService.
- Design **Elasticsearch index mappings** for contacts, segments, tracking events, and analytics.
- Implement and tune **Elasticsearch queries** (criteria engine, analytics aggregations).
- Maintain the **Outbox Pattern** implementation: `OutboxMessage` entity, `PublishDomainEventInterceptor`, `SqlOutboxProcessor`, `SqlOutboxCleaner`.
- Ensure **Azure Blob Storage** conventions for template HTML and BeeFree JSON storage.
- Guide data migration and seeding strategies for development and production.

---

## Files / Folders to Focus On

```
src/Services/InboxHero.ContactManagementApi/Infrastructure/
src/Services/InboxHero.SegmentationService/Infrastructure/
src/Services/InboxHero.EmailTemplateService/Infrastructure/
src/Services/InboxHero.CampaignService/Infrastructure/
src/Shared/InboxHero.Shared/Outbox/
src/Shared/InboxHero.Shared/
Directory.Packages.props
```

---

## Knowledge the Agent Must Maintain

### Storage Technology per Service

| Service | Primary Store | Search/Analytics | Blob |
|---|---|---|---|
| ContactManagementApi | Cosmos DB | Elasticsearch (`contacts` index) | — |
| SegmentationService | Cosmos DB | Elasticsearch (criteria queries) | — |
| EmailTemplateService | SQL Server | — | Azure Blob (HTML + BeeFree JSON) |
| CampaignService | SQL Server | — | — |
| EmailSendingService | Cosmos DB (history) | — | — |
| TrackingService | Cosmos DB | Elasticsearch (`tracking-events` index) | — |
| AnalyticsService | — | Elasticsearch (`campaign-stats` index) | — |

### Cosmos DB Container Conventions

- Partition key: always `/tenantId` unless service-specific justification exists.
- TTL: set at container or document level where data has natural expiry (e.g., tracking events: 90 days).
- No migrations — containers created via `EnsureCreatedAsync()` in development.
- `OutboxMessage` container uses partition key `/id`.

### SQL Server Migration Commands

```bash
# Add migration
dotnet ef migrations add <MigrationName> \
  --project src/Services/InboxHero.<Service> \
  --startup-project src/Services/InboxHero.<Service>

# Apply migrations (auto-applied in Development via MigrateAsync)
dotnet ef database update \
  --project src/Services/InboxHero.<Service> \
  --startup-project src/Services/InboxHero.<Service>
```

### Outbox Pattern Implementation

```csharp
// PublishDomainEventInterceptor (Shared)
// Runs inside SaveChangesAsync — reads IDomainEvents from aggregates,
// serialises them as OutboxMessage, inserts in the SAME transaction.

// SQL services relay via SqlOutboxProcessor<TDbContext>
// Cosmos DB services relay via Azure Functions Cosmos DB trigger
```

### Elasticsearch Index: contacts

Managed by `ContactManagementApi`. Key fields:
- `id`, `tenantId`, `email`, `firstName`, `lastName`, `createdAt`
- Indexed via `KafkaEventsHandler` consuming `contact-events`

### Elasticsearch Criteria Engine (SegmentationService)

`ElasticQueryFactory` + `CriteriaQueryStrategyResolver` translates `Criteria` domain objects into Elasticsearch query DSL. Strategies: `Equals`, `Contains`, `StartsWith`, `EndsWith`, `GreaterThan`, `LessThan`, composed with `And`/`Or`.

### Azure Blob Storage (EmailTemplateService)

- Container path convention: `templates/{templateId}/index.html` and `templates/{templateId}/beefree.json`
- Service: `ITemplateStorageService` / `AzureBlobTemplateStorage`
- Connection string constant: `ResourceNames.TemplateStorage`

---

## Instructions for Safe Code Modification

1. **New Cosmos DB container**: define entity, register in `DbContext.OnModelCreating`, add to `EnsureCreatedAsync` seeding. Always specify partition key.
2. **New SQL table**: add EF entity + `DbSet<T>`, create migration, apply with `MigrateAsync`. Never use `EnsureCreatedAsync` for SQL Server.
3. **New Elasticsearch index**: define mapping in a `CreateIndexIfNotExistsAsync` method called on startup; add index name constant to `ResourceNames.ElasticsearchIndex`.
4. **New Outbox event**: define event record in `InboxHero.Shared.Contracts`; ensure `[JsonSerializable]` is registered in `SharedContractsJsonContext`; ensure the relay (Azure Function or `SqlOutboxProcessor`) handles the new event type.
5. **Never** call `Database.EnsureCreatedAsync()` on SQL Server services — use `MigrateAsync()`.
6. **Never** put SQL Server migrations inside shared projects — they belong inside the owning service project.
7. **Always** add `CancellationToken` parameters to all Elasticsearch and EF Core async calls.

---

## Example Prompts

```
@data-engineering-agent Add a new Cosmos DB container for email sending history in the EmailSendingService. Define the entity, partition key, TTL, and EF Core configuration.
```

```
@data-engineering-agent Close the SQL outbox relay gap for CampaignService — add a SqlOutboxProcessor that relays OutboxMessages to the `campaigns-events` Kafka topic.
```

```
@data-engineering-agent Design the Elasticsearch index mapping for the `tracking-events` index, including field types optimised for aggregation queries on campaignId and timestamp.
```

```
@data-engineering-agent The contacts Elasticsearch index needs a new `tags` field for multi-value contact tagging. Add the mapping migration and update the ContactSearchDocument DTO.
```

```
@data-engineering-agent Review this EF Core migration — does it follow the correct conventions for the CampaignService SQL Server schema?
```
