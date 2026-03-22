---
name: "vertical-slice-architecture"
description: "Implementing features as vertical slices with Command, Handler, Endpoint, Validator"
domain: "architecture"
confidence: "high"
source: "manual"
---

## Context
InboxHero follows Vertical Slice Architecture for all backend service features. Every feature is a self-contained slice organized by domain entity and operation, not by technical layer.

## Patterns

### Folder Structure
```
Features/<Entity>/<Operation>/
├── Command.cs (or Query.cs)
├── Handler.cs
├── Endpoint.cs
└── Validator.cs (optional)
```

### Command Pattern
- Commands use `IRequest<Result<T>>` with MediatR
- Commands mutate state through domain models
- Commands emit domain events to the Outbox
- Use FluentValidation for input validation

### Query Pattern
- Queries read directly from DbContext (bypass domain models)
- Use `.AsNoTracking()` for read-only queries
- Can read from Elasticsearch when needed for search/segmentation

### Endpoint Pattern
- ASP.NET Core Minimal APIs
- Map endpoints in `Program.cs` or via extension methods
- Use JSON source generation for serialization performance

## Examples

```csharp
// Features/Campaigns/StartCampaign/StartCampaignCommand.cs
public record StartCampaignCommand(Guid CampaignId) : IRequest<Result>;

// Features/Campaigns/StartCampaign/StartCampaignHandler.cs
public class StartCampaignHandler : IRequestHandler<StartCampaignCommand, Result>
{
    // ... mutate domain, emit events via Outbox
}

// Features/Campaigns/StartCampaign/StartCampaignEndpoint.cs
public static class StartCampaignEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/campaigns/{id}/start", Handle);
}
```

## Anti-Patterns
- Do NOT organize by technical layer (Controllers/, Services/, Repositories/)
- Do NOT share handlers across features — each slice is self-contained
- Do NOT bypass MediatR for command/query dispatch
- Do NOT mix command logic with query logic in the same handler
