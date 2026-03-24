---
name: "event-driven-design"
description: "Designing and implementing event-driven communication between InboxHero microservices"
domain: "architecture"
confidence: "high"
source: "manual"
---

## Context
InboxHero uses event-driven architecture for all asynchronous inter-service communication. Events flow through Kafka topics and are produced exclusively via the Outbox Pattern.

## Patterns

### Event Flow
```
Domain Event → Outbox Table → Outbox Relay → Kafka Topic → Consumer Service
```

### Kafka Topics
| Topic | Producer | Consumer(s) |
|-------|----------|-------------|
| `contact-events` | ContactManagementApi | SegmentationService |
| `segment-events` | SegmentationService | CampaignService |
| `template-events` | EmailTemplateService | — |
| `campaigns-events` | CampaignService | AnalyticsService, EmailSendingService |
| `analytics-events` | AnalyticsService | AnalyticsService |
| `email-events` | EmailSendingService | — |

### Dead Letter Queues
Every topic has a corresponding DLQ topic (e.g., `contact-events-dlq`). Failed messages are routed to the DLQ after retry exhaustion.

### Domain Event Design
- Events are immutable records
- Events carry only the data needed by consumers
- Event type names are registered in `OutboxEventTypeResolver`
- Services register only events they actually handle to avoid MediatR no-handler failures

### Consumer Idempotency
- Use `ON CONFLICT DO NOTHING` for insert operations
- Track processed event IDs to prevent duplicate handling
- Design consumers to be safely re-runnable

## Examples

```csharp
// Domain event
public record CampaignStartedDomainEvent(Guid CampaignId, string CacheKeyPrefix) : DomainEvent;

// Outbox → Kafka → Consumer handler
public class CampaignStartedDomainEventHandler : IRequestHandler<CampaignStartedDomainEvent>
{
    public async Task Handle(CampaignStartedDomainEvent notification, CancellationToken ct)
    {
        // Read Redis cache, create snapshots, etc.
    }
}
```

## Anti-Patterns
- Direct Kafka publishing from domain code (must go through Outbox)
- HTTP calls between services for async workflows (must use Kafka)
- Sharing database connections across service boundaries
- Publishing events that contain PII unnecessarily
