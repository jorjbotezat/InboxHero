# ADR 0008: Minimal API Vertical Slices, Source-Generated Serialization & Zoneless Angular 22

- **Status**: Accepted
- **Date**: 2026-12-03
- **Services Affected**: All `src/Services/InboxHero.*` microservices, `src/Shared/InboxHero.Shared`, `src/Web/InboxHero.Web`

---

## 1. Context & Problem Statement

A platform spanning ten .NET 11 (`net11.0`) microservices, shared contracts, and a full-featured Angular SPA easily degrades into architectural drift unless code organization, wire contracts, frontend state management, and quality gates follow uniform, enforceable conventions:

1. **Feature Cohesion Without Horizontal Layering**: Across ten microservices, scattering a single HTTP use case across separate horizontal folders, pass-through service abstractions, or shared `*Dto` classes makes features hard to navigate and creates tight coupling between unrelated endpoints. InboxHero explicitly avoids MVC controllers and N-tier layering in favor of self-contained vertical feature slices.
2. **Reflection Serialization & Contract Drift**: Default reflection-based `System.Text.Json` incurs runtime metadata discovery, breaks Native AOT compatibility, and silently drifts unless types are explicitly tracked; meanwhile, internal service-to-service calls over REST JSON incur unnecessary payload and parsing overhead.
3. **Angular Change-Detection Overhead & Boilerplate**: Legacy `zone.js` monkey-patches browser APIs and triggers broad component-tree dirty checking, while `NgModule` boilerplate slows feature delivery.
4. **Maintainability Erosion**: Without automated enforcement, method lengths, cognitive complexity, duplicated helpers, and unawaited Promises creep into PRs.

---

## 2. Decision & Architecture

InboxHero enforces four cohesive engineering standards across the repository:

1. **ASP.NET Core Minimal APIs + Two-File Vertical Slice Architecture (CQRS)**: Zero MVC controllers and zero N-tier service/repository pass-through layers—handlers work directly against domain aggregates and EF Core `DbContext`.
2. **Compile-Time Source-Generated JSON (`JsonSerializerContext`) + Protobuf gRPC** for wire serialization.
3. **Zoneless Angular 22** (`provideZonelessChangeDetection()`, standalone components, signals, functional interceptors, Vitest).
4. **Zero-Warnings SonarCloud Quality Gate** integrated into both CI and local pre-PR checks.

```mermaid
flowchart TB
    subgraph Frontend["InboxHero.Web (Angular 22 Zoneless)"]
        AppCfg["app.config.ts (provideZonelessChangeDetection)"]
        Interceptors["Functional Interceptors (api -> auth + X-Tenant-Id -> error)"]
        Components["Standalone Components + signal() / computed()"]
        Vitest["Vitest (@angular/build:unit-test + jsdom)"]
        Components --> Interceptors
        AppCfg --> Interceptors
    end

    subgraph BackendSlice["Backend Vertical Slice (Features/Area/ActionName/)"]
        Endpoint["ActionNameEndpoint.cs (IEndpoint + *Request / *Response / *Item)"]
        Command["ActionNameCommand.cs / Query.cs (MediatR + Handler)"]
        Scanner["RegisterEndpointExtensions (Scrutor IEndpoint Scan under /api)"]
        Endpoint -->|"ISender.Send"| Command
        Scanner --> Endpoint
    end

    subgraph Wire["Zero-Reflection Wire Layer"]
        STJ["*JsonContext : JsonSerializerContext (TypeInfoResolverChain[0])"]
        Proto["gRPC proto3 Contracts (Grpc/Protos/*.proto)"]
    end

    subgraph Gate["Quality & Verification Gate"]
        Slnf["InboxHero.Backend.slnf (Release, 0 warnings)"]
        XUnit["xUnit v3 (xunit.v3.mtp-off) + FluentAssertions + NSubstitute (>= 80% new coverage)"]
        Sonar["SonarCloud + Local sonar.exe (0 open issues, 0.0% duplication)"]
    end

    Interceptors -->|"HTTPS + JSON"| Endpoint
    Endpoint <-->|"Compile-time serialization"| STJ
    Command <-->|"Internal binary RPC"| Proto
```

### Step-by-Step Walkthrough

#### A. ASP.NET Core Minimal APIs & Two-File Vertical Slice Architecture (No Controllers, No N-Tier)
- **Minimal APIs with `TypedResults` (Zero MVC Controllers) ([IEndpoint.cs](../../src/Shared/InboxHero.Shared/Endpoints/IEndpoint.cs) & [RegisterEndpointExtensions.cs](../../src/Shared/InboxHero.Shared/Endpoints/RegisterEndpointExtensions.cs))**:
  - InboxHero does **not** use ASP.NET Core MVC controllers (`ControllerBase` / `[ApiController]`). Every HTTP route is a Minimal API endpoint implementing `IEndpoint` (`MapEndpoint(IEndpointRouteBuilder app)`) and returning strongly typed `Microsoft.AspNetCore.Http.HttpResults` (`Ok<T>`, `Created<T>`, `NoContent`, `ProblemHttpResult`, `ServerSentEventsResult<T>`) for compile-time contract safety and accurate OpenAPI metadata.
  - `AddEndpoints(typeof(IMarker))` uses Scrutor to scan the service assembly for `IEndpoint` implementations, and `MapEndpoints()` mounts them under the `/api` route group.
- **Direct Feature Slices Over Horizontal Layers (Not N-Tier)**:
  - InboxHero is **not** an N-tier architecture: there are no pass-through `ApplicationService` classes or generic `IRepository<T>` wrappers sitting in front of Entity Framework Core.
  - Instead, each use case lives in `Features/<Area>/<ActionName>/` split across **exactly two files** (for example, [CreateContactEndpoint.cs](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Create/CreateContactEndpoint.cs) + [CreateContactCommand.cs](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Create/CreateContactCommand.cs)):
    1. **`<ActionName>Endpoint.cs`**: Maps the Minimal API route (`app.MapGet` / `MapPost` / `MapPut` / `MapDelete`), enforces `.RequireAuthorization(InboxHeroPolicies.<Policy>)`, injects `ITenantContext` + MediatR `ISender`, and defines the slice's dedicated `*Request`, `*Response`, and `*Item` records (never `*Dto`).
    2. **`<ActionName>Command.cs` (or `<ActionName>Query.cs`)**: Defines the MediatR `IRequest<T>` record AND its `*CommandHandler` / `*QueryHandler`, which coordinates domain aggregate logic (`Contact`, `Segment`, `Campaign`, `Tenant`) and queries/persists directly via the service's EF Core `DbContext` (or focused infrastructure port such as Elasticsearch / gRPC).
- **Structural & Readability Rules ([AGENTS.md](../../AGENTS.md))**:
  - Standard `using` directives are consolidated per project in `GlobalUsings.cs` (grouped and sorted cleanly) so feature, domain, and test files remain free of repetitive namespace headers.
  - Outside `Features/<Area>/<ActionName>/`, every `public` class, record, interface (`I<Name>.cs`), and enum lives in its own `.cs` file—interfaces and implementations are never co-located.
  - Methods target `~15–25` lines (strict `<= 50`-line build ceiling enforced via Sonar `S138`) with `public` methods declared first, followed by `internal`/`protected`, then `private`.
  - Shared cross-cutting helpers in `InboxHero.Shared` (`ChannelSubscriberHub<TKey, TItem>`, `BatchKafkaConsumerBase`, `RelationalOutboxProcessorBase<TContext>`, `AzureBlobTextStorageHelper`, `InboxHero.Shared.Exports`, `ValidHtmlAttribute` / `ValidJsonAttribute`) are reused instead of duplicated across services.

#### B. Zero-Reflection Serialization: STJ Source Generation & Protobuf gRPC
- **Compile-Time JSON (`*JsonContext.cs`)**:
  - Every HTTP/Kafka service maintains a `partial class *JsonContext : JsonSerializerContext` (such as [AnalyticsJsonContext.cs](../../src/Services/InboxHero.AnalyticsService/Serialization/AnalyticsJsonContext.cs), [ContactManagementJsonContext.cs](../../src/Services/InboxHero.ContactManagementApi/Serialization/ContactManagementJsonContext.cs), [SegmentationServiceJsonContext.cs](../../src/Services/InboxHero.SegmentationService/Serialization/SegmentationServiceJsonContext.cs)).
  - Configured with `[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]` and `[JsonSerializable(typeof(...))]` for every request, response, nested item, enum, and domain event.
  - Registered first in Minimal API options (`options.SerializerOptions.TypeInfoResolverChain.Insert(0, AnalyticsJsonContext.Default);` in [Program.cs](../../src/Services/InboxHero.AnalyticsService/Program.cs)), eliminating runtime reflection for API payloads and Kafka envelopes.
- **Schema-First Internal gRPC (`*.proto`)**:
  - High-volume or strongly typed internal service-to-service boundaries use `proto3` contracts rather than internal HTTP JSON—e.g. [contact_export.proto](../../src/Services/InboxHero.ContactManagementApi/Grpc/Protos/contact_export.proto) (`StreamContacts` server streaming), [engagement.proto](../../src/Services/InboxHero.AnalyticsService/Grpc/Protos/engagement.proto) (`StreamEngagement` server streaming), `getHtmlEmailTemplate.proto`, `getSegment.proto`, `listSegmentContacts.proto`, `segment_seed.proto`, `tenant_seed.proto`, `tracking.proto`, plus `#78`'s `campaign_targets.proto` and `contact_schema.proto` (PRs `#112`–`#114`).

#### C. Zoneless Angular 22 Frontend (`src/Web/InboxHero.Web`)
- **Zoneless Bootstrapping ([app.config.ts](../../src/Web/InboxHero.Web/src/app/app.config.ts), [angular.json](../../src/Web/InboxHero.Web/angular.json), [package.json](../../src/Web/InboxHero.Web/package.json))**:
  - Configured with `provideZonelessChangeDetection()` and `"polyfills": []`—no `zone.js` or `@angular/animations` runtime overhead.
  - All components are `standalone: true` using Angular `22.3.x`, Angular Material (`22.3.x`), TypeScript `6.0.x`, `angular-auth-oidc-client` (`22.x`), and `signal()` / `computed()` state (e.g., [segment-list.component.ts](../../src/Web/InboxHero.Web/src/app/features/segments/list/segment-list.component.ts) with `takeUntilDestroyed(this.destroyRef)`).
- **Auth Bootstrap & Functional HTTP Interceptor Pipeline**:
  - `APP_INITIALIZER` runs `oidc.checkAuth(...)` and eagerly seeds `authService.setAccessToken(...)` before route guards evaluate so browser refreshes on protected routes do not bounce to `/login`.
  - `provideHttpClient(withXhr(), withInterceptors([apiInterceptor, authInterceptor, errorInterceptor]))` chains three focused `HttpInterceptorFn` functions:
    1. [api.interceptor.ts](../../src/Web/InboxHero.Web/src/app/core/interceptors/api.interceptor.ts): prepends `environment.apiUrl` to relative URLs and sets `Content-Type: application/json` (skipping `FormData` so the browser sets multipart boundaries).
    2. [auth.interceptor.ts](../../src/Web/InboxHero.Web/src/app/core/interceptors/auth.interceptor.ts): skips Keycloak URLs, pulls the current token from `OidcSecurityService`, and injects `Authorization: Bearer <token>` + `X-Tenant-Id`.
    3. [error.interceptor.ts](../../src/Web/InboxHero.Web/src/app/core/interceptors/error.interceptor.ts): centralizes HTTP `400`–`500` error toast notifications via `NotificationService`.
- **Fast Unit Testing with Vitest**:
  - Configured via `"@angular/build:unit-test"` with `vitest` (`4.0.8`) and `jsdom` (`31.0.1`), replacing slower Karma/Jasmine browser runners.

#### D. Zero-Warnings Quality Gate ([sonarcloud-maintainability.md](../../.agents/rules/sonarcloud-maintainability.md))
- **Backend Builds & Tests**: Built and tested in `Release` against `InboxHero.Backend.slnf` (which excludes `InboxHero.Web.esproj` from CI NuGet restore while keeping it in `InboxHero.sln` for Visual Studio), using **xUnit v3** (`xunit.v3.mtp-off` `4.0.3` with `<OutputType>Exe</OutputType>` so OpenCover XML collection works seamlessly and `TestContext.Current.CancellationToken` enforces responsive test cancellation), **FluentAssertions**, and **NSubstitute**, targeting **0 warnings, 0 errors**.
- **Pre-PR & PR SonarCloud Zero-Warnings Gate**:
  - Before opening a PR, local `sonar.exe` runs secrets scanning (`sonar analyze secrets <changed-files>`) and local snippet analysis; post-PR CI verifies **0 open issues** across all severities (`BLOCKER` through `INFO`, including Roslyn `IDE*`/`CA*`, `csharpsquid:*`, `typescript:S9383` requiring `void` on unawaited Promises, and `githubactions:S7637` SHA-pinning), **Maintainability A**, **0.0% new duplication**, and **`>= 80%` new code coverage**.

---

## 3. Trade-Offs & Alternatives Considered

| Choice | Alternative Considered | Why InboxHero Chose This & Caveats |
| --- | --- | --- |
| **Minimal APIs (`IEndpoint` + `TypedResults`) & two-file vertical slices (`*Endpoint.cs` + `*Command/Query.cs`) directly over `DbContext` / Aggregates** | MVC controllers, horizontal pass-through layers, or 6+ single-type files per slice | Eliminates MVC controller ceremony and redundant wrapper layers while co-locating everything needed to understand or modify an API feature in two adjacent files. *Caveat*: requires discipline not to couple unrelated slices by sharing `*Request`/`*Response` records across `Features/` folders. |
| **STJ `JsonSerializerContext` + internal gRPC `proto3`** | Reflection-only JSON everywhere | Compile-time JSON cuts allocation/startup cost and catches missing serialization metadata early; Protobuf keeps internal streaming (`StreamContacts`, `StreamEngagement`, `SearchCampaignTargets`) compact and strongly typed. *Caveat*: developers must remember to register new contracts in `*JsonContext.cs`. |
| **Zoneless Angular 22 (`provideZonelessChangeDetection`) + signals** | Legacy `zone.js` + RxJS `BehaviorSubject` stores | Eliminates `zone.js` bundle/runtime overhead and ties DOM updates directly to reactive signals. *Caveat*: third-party libraries or async callbacks outside signals must trigger updates cleanly (e.g., via signals or `ChangeDetectorRef` when needed). |
| **Zero-warnings SonarCloud gate (`INFO` included, `>= 80%` new coverage)** | Enforcing only `BLOCKER`/`CRITICAL` quality gate rules | Prevents slow accumulation of `IDE*`/`CA*` noise, overly long methods (`S138`), and untested infrastructure helpers. *Caveat*: requires writing unit tests alongside any newly extracted shared helper before merge. |

---

## 4. Key Code References

| Component | File |
| --- | --- |
| **Endpoint Discovery & Sample Vertical Slice** | [IEndpoint.cs](../../src/Shared/InboxHero.Shared/Endpoints/IEndpoint.cs), [RegisterEndpointExtensions.cs](../../src/Shared/InboxHero.Shared/Endpoints/RegisterEndpointExtensions.cs), [CreateContactEndpoint.cs](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Create/CreateContactEndpoint.cs), [CreateContactCommand.cs](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Create/CreateContactCommand.cs) |
| **STJ Source Generation & Wiring** | [AnalyticsJsonContext.cs](../../src/Services/InboxHero.AnalyticsService/Serialization/AnalyticsJsonContext.cs), [ContactManagementJsonContext.cs](../../src/Services/InboxHero.ContactManagementApi/Serialization/ContactManagementJsonContext.cs), [SegmentationServiceJsonContext.cs](../../src/Services/InboxHero.SegmentationService/Serialization/SegmentationServiceJsonContext.cs), [Program.cs](../../src/Services/InboxHero.AnalyticsService/Program.cs) |
| **Internal gRPC Contracts** | [contact_export.proto](../../src/Services/InboxHero.ContactManagementApi/Grpc/Protos/contact_export.proto), [engagement.proto](../../src/Services/InboxHero.AnalyticsService/Grpc/Protos/engagement.proto) |
| **Angular 22 Zoneless & Interceptors** | [app.config.ts](../../src/Web/InboxHero.Web/src/app/app.config.ts), [api.interceptor.ts](../../src/Web/InboxHero.Web/src/app/core/interceptors/api.interceptor.ts), [auth.interceptor.ts](../../src/Web/InboxHero.Web/src/app/core/interceptors/auth.interceptor.ts), [error.interceptor.ts](../../src/Web/InboxHero.Web/src/app/core/interceptors/error.interceptor.ts), [segment-list.component.ts](../../src/Web/InboxHero.Web/src/app/features/segments/list/segment-list.component.ts), [angular.json](../../src/Web/InboxHero.Web/angular.json), [package.json](../../src/Web/InboxHero.Web/package.json) |
| **Conventions & Quality Gates** | [AGENTS.md](../../AGENTS.md), [sonarcloud-maintainability.md](../../.agents/rules/sonarcloud-maintainability.md) |
