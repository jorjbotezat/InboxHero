---
name: "cqrs-mediatr"
description: "Implementing CQRS with MediatR for command/query separation"
domain: "backend"
confidence: "high"
source: "manual"
---

## Context
InboxHero uses CQRS (Command Query Responsibility Segregation) with MediatR to separate read and write operations. Commands modify state through domain models; queries bypass the domain and read directly from the database.

## Patterns

### Command Path
```
HTTP Request → Minimal API Endpoint → MediatR.Send(Command)
  → Handler loads aggregate → Domain logic → Domain events → SaveChanges (+ Outbox)
```

### Query Path
```
HTTP Request → Minimal API Endpoint → MediatR.Send(Query)
  → Handler reads DbContext directly (AsNoTracking) → Returns DTO
```

### Command Design
- Commands are `IRequest<Result<T>>` records
- Handlers load aggregates, apply domain logic, emit domain events
- FluentValidation validates commands before handler execution
- Domain events are added to the aggregate and persisted via Outbox

### Query Design
- Queries are `IRequest<Result<T>>` records
- Handlers read directly from DbContext with `AsNoTracking()`
- Can read from Elasticsearch for search/segmentation use cases
- Never modify state in a query handler

### Result Pattern
Use `Result<T>` wrapper for explicit success/failure handling instead of exceptions for expected failures.

## Examples

```csharp
// Command
public record CreateCampaignCommand(string Name, Guid SegmentId) : IRequest<Result<Guid>>;

// Command Handler
public class CreateCampaignHandler : IRequestHandler<CreateCampaignCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateCampaignCommand request, CancellationToken ct)
    {
        var campaign = Campaign.Create(request.Name, request.SegmentId);
        dbContext.Campaigns.Add(campaign);
        await dbContext.SaveChangesAsync(ct);
        return Result.Ok(campaign.Id);
    }
}

// Query
public record GetCampaignQuery(Guid Id) : IRequest<Result<CampaignDto>>;

// Query Handler
public class GetCampaignHandler : IRequestHandler<GetCampaignQuery, Result<CampaignDto>>
{
    public async Task<Result<CampaignDto>> Handle(GetCampaignQuery request, CancellationToken ct)
    {
        var campaign = await dbContext.Campaigns
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.Id, ct);
        return campaign is null ? Result.NotFound() : Result.Ok(campaign.ToDto());
    }
}
```

## Anti-Patterns
- Modifying state in query handlers
- Using domain models for read operations (unnecessary overhead)
- Throwing exceptions for expected failures instead of using Result pattern
- Skipping FluentValidation for command inputs
- Bypassing MediatR pipeline for command/query dispatch
