# InboxHero — Copilot Instructions

## Build & Test

```bash
# Run full stack (requires Docker)
dotnet run --project src/Aspire/InboxHero.AppHost

# Build entire solution
dotnet build InboxHero.sln

# Run all tests
dotnet test

# Run a single test class or method
dotnet test --filter "FullyQualifiedName~AnalyticsEventIngestedHandlerTests"
dotnet test --filter "FullyQualifiedName~AnalyticsEventIngestedHandlerTests.Handle_EmailOpened_ShouldCallUpdateAsyncForBothIndexes"

# Frontend (Angular)
cd src/Web/InboxHero.Web
npm start        # ng serve on port 4200
npm test         # Karma/Jasmine
npm run lint     # ESLint
```

## Architecture

InboxHero is a distributed email-marketing platform with 8 backend microservices, an API Gateway, Azure Functions, and an Angular 21 SPA. All services are orchestrated by **.NET Aspire** (`src/Aspire/InboxHero.AppHost/Program.cs`).

```
Angular SPA (port 4200)
    └── API Gateway / YARP (5000/5001) — aggregates all services + Keycloak auth
         ├── ContactManagementApi    (5100) — Cosmos DB, Kafka, Elasticsearch
         ├── SegmentationService     (5102) — Cosmos DB, Kafka, Elasticsearch
         ├── EmailTemplateService    (5104) — SQL Server, Azure Blob, Kafka
         ├── CampaignService         (5108) — SQL Server, Kafka, Redis
         ├── EmailSendingService     (5110) — Akka.NET actors, Kafka, Redis, SMTP
         ├── AnalyticsService        (5106) — PostgreSQL, Kafka, Redis
         ├── EngagementProjectionService (5112) — Kafka → Elasticsearch projections
         └── TenantManagementService (5114) — SQL Server, Keycloak admin API
```

**Cross-cutting infrastructure (shared libraries):**
- `InboxHero.Shared` — endpoints, Kafka, outbox, EF interceptors, auth, tenant middleware
- `InboxHero.Shared.Kernel` — DDD base types (`Entity`, `DomainEvent`, `ValueObject`, `IAggregateRoot`)
- `InboxHero.Shared.Contracts` — Kafka envelope, cross-service event contracts, serialization

## Key Conventions

### Vertical Slice Architecture

Every feature lives in `Features/<Domain>/<Operation>/`. A typical slice contains two files:

```
Features/Contacts/Create/
    CreateContactCommand.cs   — MediatR IRequest<T> record + IRequestHandler
    CreateContactEndpoint.cs  — IEndpoint implementation + request DTO
```

### Endpoint Pattern

All endpoints implement `IEndpoint` from `InboxHero.Shared.Endpoints`:

```csharp
public sealed class CreateContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/contacts", async (...) => await HandleAsync(...))
           .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
           .Produces<Contact>(StatusCodes.Status201Created)
           .WithTags(nameof(Contact))
           .WithName(nameof(CreateContactEndpoint));
    }

    public async Task<Created<Contact>> HandleAsync(...) { ... }
}
```

- Endpoints are discovered via `AddEndpoints(typeof(IServiceMarker))` (Scrutor assembly scan).
- `MapEndpoints()` maps all discovered endpoints under an `/api` group.
- Each service has a marker interface (e.g., `IContactManagementApiMarker`) used for assembly scanning.

### CQRS with MediatR

Commands and queries are `sealed record` types implementing `IRequest<T>`. Handlers are co-located in the same file.

### Middleware Pipeline Order

```csharp
app.UseAuthentication();
app.UseTenantContext();       // reads X-Tenant-Id header; validates GUID
app.UseAuthorization();
app.MapDefaultEndpoints();   // health checks + exception handler
app.MapEndpoints();          // all IEndpoint registrations under /api
```

`UseTenantContext()` is called inside `MapDefaultEndpoints()` — do not call it manually before that.

### Tenant Context

- Every authenticated request carries `X-Tenant-Id` (GUID). The middleware validates it and populates `ITenantContext`.
- `AddServiceDefaults()` already calls `AddTenantContext()` — do not register it twice.
- **Public tracking endpoints** (`/api/t/o`, `/api/t/c`) are `[AllowAnonymous]` and derive `TenantId` from a database lookup (not from the JWT or header).

### Outbox Pattern

Domain events are written to the outbox atomically with the aggregate save:

1. **Aggregate** calls `AddDomainEvent(new SomeDomainEvent(this))` in the constructor or mutation method.
2. **`PublishDomainEventInterceptor`** (EF Core `SaveChangesInterceptor`) serializes domain events into `OutboxMessage` rows in the same `SaveChangesAsync` call.
3. **Background outbox processor** reads unprocessed messages and publishes them to Kafka as `OutboxEnvelope` JSON.

All Kafka messages use the shared `OutboxEnvelope` wrapper (`InboxHero.Shared.Contracts.Messaging`).

### Kafka Consumer Registration

Each consuming service registers an `OutboxEventTypeResolver` and explicitly registers the events it handles:

```csharp
var resolver = new OutboxEventTypeResolver();
resolver.Register<ContactCreatedDomainEvent>();   // non-DomainEvent: must be manual
resolver.RegisterFromAssembly(assembly);           // auto-registers DomainEvent subclasses
```

`KafkaEventsHandler` (background service) dispatches received events via `IMediator.Send()`.
DLQ topic convention: `{topic-name}-dlq`.

### Authentication & Authorization

```csharp
builder.Services.AddInboxHeroAuth(builder.Configuration); // JWT + Keycloak + tenant policies
```

Predefined policies in `InboxHeroPolicies`: `RequiresContactManager`, `RequiresCampaignManagerOrTenantOwner`, `RequiresTemplateDesigner`, `RequiresAnalystOrTenantOwner`, `RequiresTenantOwner`, `RequiresPlatformAdmin`.

Keycloak config comes from environment variables injected by AppHost: `Keycloak__auth-server-url` and `KeycloakAdmin__AuthServerUrl`.

### Entity Base Classes

```csharp
// All domain entities extend Entity (provides Id, TenantId, DomainEvents)
public sealed class Contact : AuditableEntity, IAggregateRoot { ... }

// Entity.Id uses UUIDv7 (time-ordered) by default
public Guid Id { get; set; } = Guid.CreateVersion7();
```

### JSON Source Generation

Each service registers a `JsonSerializerContext` via `TypeInfoResolverChain`:

```csharp
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Add(ServiceJsonContext.Default);
    options.SerializerOptions.TypeInfoResolverChain.Add(SharedContractsJsonContext.Default);
});
```

Do not add new API-visible types without adding them to the relevant `JsonSerializerContext`.

### EmailSendingService — Akka.NET

`EmailSendingService` uses Akka.NET for actor-based email dispatch. The actor hierarchy is:
`CampaignCoordinatorActor` → `TenantCoordinatorActor` → `EmailSenderActor`.
Avoid direct HTTP calls from within actors; use tell/ask patterns.

### Global Settings

- Target framework: `net11.0` (set in `Directory.Build.props`)
- `TreatWarningsAsErrors = true` — all warnings must be resolved
- `Nullable = enable` — nullable reference types enforced everywhere
- Each service has `GlobalUsings.cs` for commonly imported namespaces

## Testing

- Framework: **xUnit** + **FluentAssertions** + **NSubstitute**
- Tests live in `tests/Services/<ServiceName>.Tests/`
- Currently, unit tests focus on handler logic with mocked dependencies (no integration test harness yet)
- Use `Substitute.For<IInterface>()` for mocks, not Moq

---

# Copilot Coding Agent — Squad Instructions

You are working on a project that uses **Squad**, an AI team framework. When picking up issues autonomously, follow these guidelines.

## Team Context

Before starting work on any issue:

1. Read `.squad/team.md` for the team roster, member roles, and your capability profile.
2. Read `.squad/routing.md` for work routing rules.
3. If the issue has a `squad:{member}` label, read that member's charter at `.squad/agents/{member}/charter.md` to understand their domain expertise and coding style — work in their voice.

## Capability Self-Check

Before starting work, check your capability profile in `.squad/team.md` under the **Coding Agent → Capabilities** section.

- **🟢 Good fit** — proceed autonomously.
- **🟡 Needs review** — proceed, but note in the PR description that a squad member should review.
- **🔴 Not suitable** — do NOT start work. Instead, comment on the issue:
  ```
  🤖 This issue doesn't match my capability profile (reason: {why}). Suggesting reassignment to a squad member.
  ```

## Branch Naming

Use the squad branch convention:
```
squad/{issue-number}-{kebab-case-slug}
```
Example: `squad/42-fix-login-validation`

## PR Guidelines

When opening a PR:
- Reference the issue: `Closes #{issue-number}`
- If the issue had a `squad:{member}` label, mention the member: `Working as {member} ({role})`
- If this is a 🟡 needs-review task, add to the PR description: `⚠️ This task was flagged as "needs review" — please have a squad member review before merging.`
- Follow any project conventions in `.squad/decisions.md`

## Decisions

If you make a decision that affects other team members, write it to:
```
.squad/decisions/inbox/copilot-{brief-slug}.md
```
The Scribe will merge it into the shared decisions file.
