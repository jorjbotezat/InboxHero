---
name: "akka-net-actors"
description: "Designing and implementing Akka.NET actor systems for high-throughput email processing"
domain: "email-sending"
confidence: "high"
source: "manual"
---

## Context
The EmailSendingService uses Akka.NET to build a high-throughput email dispatch pipeline. The actor model provides natural concurrency, fault tolerance, and backpressure for sending millions of emails.

## Patterns

### Actor Hierarchy
```
ActorSystem
└── CampaignCoordinatorActor (singleton)
    └── CampaignActor (one per active campaign)
        └── BatchActor (one per batch of recipients)
            └── SendActor (one per email send)
```

### Message Protocol
- Messages are immutable records
- Use `Tell` for fire-and-forget; `Ask` only when response is needed
- Message types define the actor's contract

### Supervision Strategy
- `OneForOneStrategy` — isolate failures to individual actors
- Campaign actors restart on transient SMTP failures
- Permanent failures (invalid recipient) are logged and skipped
- Batch actors track completion and report to campaign actors

### Redis Cache Integration
- CampaignService caches snapshot data in Redis before starting a campaign
- EmailSendingService reads cached contacts, template, metadata, and links
- Cache keys follow pattern: `campaign:{campaignId}:*`

### Template Rendering
- Fluid template engine for Liquid-compatible rendering
- Contact field substitution: `{{contact.FirstName}}`, `{{contact.Email}}`
- Tracking URL injection: open pixel and HMAC-signed click redirects

## Examples

```csharp
// Actor receiving a batch to send
public class BatchActor : ReceiveActor
{
    public BatchActor()
    {
        Receive<SendBatchMessage>(msg => HandleBatch(msg));
        Receive<SendCompleted>(msg => HandleCompletion(msg));
    }
}

// Immutable message
public record SendBatchMessage(Guid CampaignId, IReadOnlyList<Contact> Recipients);
```

## Anti-Patterns
- Sharing mutable state between actors
- Using `Ask` when `Tell` suffices (adds latency)
- Blocking inside actors (`Task.Wait()`, `Task.Result`)
- Creating actors without proper supervision strategies
- Hardcoding SMTP settings instead of using adapter abstraction
