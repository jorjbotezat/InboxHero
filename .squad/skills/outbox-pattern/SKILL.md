---
name: "outbox-pattern"
description: "Implementing reliable event publishing via the Outbox Pattern"
domain: "messaging"
confidence: "high"
source: "manual"
---

## Context
The Outbox Pattern ensures reliable event publishing by storing domain events in an outbox table within the same database transaction as the domain state change. A background relay process then publishes events to Kafka.

## Patterns

### Flow
```
1. Business transaction writes domain state + outbox entry (same DB transaction)
2. OutboxProcessor polls outbox table for unpublished entries
3. OutboxProcessor publishes to Kafka
4. OutboxProcessor marks entry as published
```

### Implementations in InboxHero
- **Cosmos DB Outbox**: Used by ContactManagementApi — events stored in Cosmos DB, relayed via Azure Functions Cosmos trigger
- **SQL Server Outbox**: Used by CampaignService, EmailTemplateService — `EfCoreOutboxProcessor`
- **PostgreSQL Outbox**: Used by AnalyticsService — `NpgsqlOutboxProcessor`

### Event Type Resolution
`OutboxEventTypeResolver.RegisterFromAssembly` registers all concrete `DomainEvent` types implementing `IRequest` or `INotification`. Services should register only events they actually handle.

### Key Classes
- `OutboxMessage` — The outbox table entry (EventType, Payload, CreatedAt, ProcessedAt)
- `OutboxProcessor` — Background service that polls and publishes
- `KafkaEventsHandler` — Deserializes and dispatches events on the consumer side

## Examples

```csharp
// Writing to outbox (inside a domain handler)
aggregate.AddDomainEvent(new CampaignStartedDomainEvent(campaign.Id, cacheKeyPrefix));
await dbContext.SaveChangesAsync(ct); // Domain state + outbox in same transaction

// Outbox relay runs as a background service
services.AddHostedService<EfCoreOutboxProcessor>();
```

## Anti-Patterns
- Publishing to Kafka directly from domain handlers (bypasses transactional guarantee)
- Using separate transactions for domain state and outbox entry
- Registering event types from assemblies that the service doesn't consume (causes MediatR no-handler failures)
- Forgetting to register the outbox processor as a hosted service
