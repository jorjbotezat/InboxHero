---
name: inboxhero-vertical-slice
description: >-
  Enforces InboxHero backend vertical slice architecture and naming conventions when creating or editing Minimal API endpoints, MediatR commands/queries, and request/response models across any InboxHero microservice. Use whenever adding or modifying backend endpoints or features.
---

# InboxHero Vertical Slice & Endpoint Conventions

Follow these conventions strictly whenever creating or modifying backend features across `src/Services/InboxHero.*`.

## 1. Naming Conventions (No `Dto` Suffix)

- **NEVER use the `Dto` suffix** for HTTP request, response, or nested contract types.
- Use explicit, role-based suffixes instead:
  - **`*Request`**: Incoming HTTP request payload records (e.g., `CreateContactRequest`, `StageCsvImportRequest`).
  - **`*Response`**: Outgoing HTTP response payload records (e.g., `CampaignSummaryResponse`, `AnalyzeCsvImportResponse`).
  - **`*Item`**: Nested collection element records inside a request or response (e.g., `CsvColumnMappingItem`, `RecipientEngagementItem`).
  - **`*Command` / `*CommandHandler`**: MediatR state-changing request and handler.
  - **`*Query` / `*QueryHandler`**: MediatR read-only request and handler.

## 2. Two-File Vertical Slice Structure

Every feature slice lives in its own folder under `Features/<Area>/<ActionName>/` and uses **two files**:

```text
Features/<Area>/<ActionName>/
├── <ActionName>Endpoint.cs          # File 1: IEndpoint + *Request / *Response / *Item records
└── <ActionName>Command.cs           # File 2: *Command (or *Query) + *CommandHandler (or *QueryHandler)
```

### File 1: `<ActionName>Endpoint.cs`
Contains **both**:
1. The `public sealed class <ActionName>Endpoint : IEndpoint` implementation.
2. All `*Request`, `*Response`, and `*Item` records used by that endpoint.

```csharp
namespace InboxHero.<Service>.Features.<Area>.<ActionName>;

public sealed class <ActionName>Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/<resource>",
            async (<ActionName>Request request, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(request, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.<Policy>)
            .Produces<<ActionName>Response>(StatusCodes.Status200OK)
            .WithTags("<Tag>")
            .WithName(nameof(<ActionName>Endpoint))
            .WithSummary("<Short summary>")
            .WithDescription("<Detailed description>");
    }

    private static async Task<Ok<<ActionName>Response>> HandleAsync(
        <ActionName>Request request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new <ActionName>Command(tenantContext.TenantId, request.Name);
        var result = await sender.Send(command, cancellationToken);
        return TypedResults.Ok(result);
    }
}

public sealed record <ActionName>Request(string Name);

public sealed record <ActionName>Response(Guid Id, string Name);
```

### File 2: `<ActionName>Command.cs` (or `<ActionName>Query.cs`)
Contains **both**:
1. The `public sealed record <ActionName>Command(...) : IRequest<TResponse>;` (or `<ActionName>Query`).
2. The `public sealed class <ActionName>CommandHandler(...) : IRequestHandler<<ActionName>Command, TResponse>` (or `<ActionName>QueryHandler`).

```csharp
namespace InboxHero.<Service>.Features.<Area>.<ActionName>;

public sealed record <ActionName>Command(
    Guid TenantId,
    string Name) : IRequest<<ActionName>Response>;

public sealed class <ActionName>CommandHandler(
    <Service>DbContext dbContext) : IRequestHandler<<ActionName>Command, <ActionName>Response>
{
    public async Task<<ActionName>Response> Handle(
        <ActionName>Command request,
        CancellationToken cancellationToken)
    {
        // Business logic & persistence
        await dbContext.SaveChangesAsync(cancellationToken);
        return new <ActionName>Response(Guid.NewGuid(), request.Name);
    }
}
```

## 3. Concise Methods (~25 Lines Max) & Separate Interface Files

- **Method Length**: Keep every method in endpoints, handlers, and infrastructure services concise (**~15–25 lines max**), single-purpose, with shallow nesting and early returns. Decompose multi-step handlers into private helper methods.
- **Separate Interface Files**: Never define a `public interface I<Name>` in the same `.cs` file as its implementing class. Always place the interface in `I<Name>.cs` and the implementation in `<Name>.cs`.
- **.NET 11 (`net11.0`) & C# 15**: Use modern C# 15 syntax (primary constructors, collection expressions with `[with(...)]` arguments, pattern matching, `TypedResults.ServerSentEvents` for SSE endpoints).

## 4. Source-Generated JSON Serialization Checklist

Whenever you add a new `*Request`, `*Response`, `*Item`, enum, or event record in a service that uses a `JsonSerializerContext` (e.g., `ContactManagementJsonContext` in `InboxHero.ContactManagementApi`), always register the new types with `[JsonSerializable(typeof(...))]` on that service's `JsonSerializerContext`.
