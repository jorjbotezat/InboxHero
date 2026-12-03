# InboxHero Workspace Rules

## 1. Architecture Overview

InboxHero is a distributed email-marketing platform orchestrated by **.NET Aspire** (`src/Aspire/InboxHero.AppHost/Program.cs`) targeting **.NET 11 (`net11.0`)** and **zoneless Angular 22** (see `docs/adr/README.md` for full Architecture Decision Records `0001`–`0008`):

- **`InboxHero.ApiGateway`** (`5000`/`5001`) — YARP reverse proxy + Scalar OpenAPI UI + Keycloak authentication + HMAC-signed async export downloads & hourly blob TTL cleanup (Azure Blob Storage).
- **`InboxHero.ContactManagementApi`** (`5100`/`5101`) — Contacts, custom field schemas, & async CSV exports (Cosmos DB, Azure Table Storage for CSV import staging, Azure Blob Storage for exports, PostgreSQL `pgvector` for learned column mappings, Akka.NET actors, Kafka, Elasticsearch).
- **`InboxHero.SegmentationService`** (`5102`/`5103`) — Dynamic & static segments & async CSV exports (Cosmos DB, Azure Blob Storage, Kafka, Elasticsearch).
- **`InboxHero.EmailTemplateService`** (`5104`/`5105`) — Tenant email templates (SQL Server, Azure Blob Storage, Kafka).
- **`InboxHero.AnalyticsService`** (`5106`/`5107`) — Campaign & contact analytics, PostgreSQL materialized views, AI executive summaries, async multi-sheet Excel exports, SSE live metrics, and HMAC tracking endpoints (PostgreSQL, Azure Blob Storage, Kafka, Redis).
- **`InboxHero.CampaignService`** (`5108`/`5109`) — Campaign lifecycle & scheduling (SQL Server, Kafka, Redis).
- **`InboxHero.EmailSendingService`** (`5110`/`5111`) — Akka.NET actor-based email dispatch, Fluid rendering, and simulated/SMTP delivery (Akka.NET, Kafka, Redis, Azure App Configuration, Mailpit).
- **`InboxHero.EngagementProjectionService`** (`5112`/`5113`) — Projects open/click/delivery events from Kafka into Elasticsearch indices.
- **`InboxHero.TenantManagementService`** (`5114`/`5115`) — Tenants, invitations, and role management (SQL Server, Keycloak Admin API).
- **`InboxHero.TemplateCatalogService`** (`5116`/`5117`) — Global starter email template catalog (PostgreSQL, Azure Blob Storage).
- **`InboxHero.Web`** (`4200`) — Zoneless Angular 22 standalone-component SPA using signals (`signal`, `computed`), Angular Material, and Vitest (`@angular/build:unit-test`).

---

## 2. Backend Vertical Slice & Code Conventions

When creating or modifying endpoints and features in `src/Services/InboxHero.*` (see `.agents/skills/inboxhero-vertical-slice/SKILL.md` for full templates):

1. **No `Dto` Suffix**: Never use the `Dto` suffix for request, response, or nested contract models. Always use `*Request`, `*Response`, and `*Item`.
2. **Two-File Vertical Slice Layout**: Place each feature slice in `Features/<Area>/<ActionName>/` split across exactly two files:
   - **`<ActionName>Endpoint.cs`**: Contains the `IEndpoint` class AND the `*Request`, `*Response`, and `*Item` records.
   - **`<ActionName>Command.cs` (or `<ActionName>Query.cs`)**: Contains the MediatR `*Command` / `*Query` record AND its `*CommandHandler` / `*QueryHandler` class.
3. **One Public Type Per File Outside `Features/`**: Outside `Features/<Area>/<ActionName>/`, place every `public` class, record, interface (`I<Name>.cs`), and enum in its own `.cs` file. Never place an `interface` (`I*`) and its implementing class in the same `.cs` file.
4. **Concise Methods (~25 Lines Max, Hard Build Limit 50 via Sonar `S138`) & Member Ordering**: Keep methods short (~15–25 lines, strictly $\le 50$ lines in `src/`), single-purpose, with shallow nesting and early returns. Always declare **`public` methods first**, followed by `internal`/`protected` methods, followed by **`private` methods** (never interleave `private` methods above or between `public` methods).
5. **JSON Source Generation**: Register any new `*Request`, `*Response`, `*Item`, enum, or event types in the service's `JsonSerializerContext` (`[JsonSerializable(typeof(...))]`).
6. **C# & EF Core Style**:
   - Consolidate standard `using` directives in each project's `GlobalUsings.cs` (grouped and sorted cleanly, `System.*` first), use file-scoped namespaces, and use `sealed` on classes/records where appropriate.
   - When querying EF Core Cosmos DB with `WithPartitionKey(...)`, pass the strongly-typed CLR value matching `HasPartitionKey` (e.g., `WithPartitionKey(tenantId)` as `Guid`, **never** `tenantId.ToString()`).
7. **Outbox & Kafka**:
   - Domain events added via `AddDomainEvent(...)` on `Entity` subclasses are persisted to `OutboxMessage` atomically by `PublishDomainEventInterceptor` during `SaveChangesAsync`.
   - Consuming services register handled event types in `OutboxEventTypeResolver`.
8. **Testing**:
   - Use **xUnit v3** (`xunit.v3.mtp-off`, `<OutputType>Exe</OutputType>`, passing `TestContext.Current.CancellationToken` to async calls) + **FluentAssertions** + **NSubstitute** (`Substitute.For<IInterface>()`).

---

## 3. Pre-PR Local SonarQube CLI Gate & Code Review

Before creating any GitHub Pull Request (`gh pr create`), the reviewer agent (or active agent) **MUST** run the local SonarQube checks (`$env:LOCALAPPDATA\sonarqube-cli\bin\sonar.exe`, linked to `jorjbotezat_InboxHero` via `.sonar-config.json` and `sonar-project.properties`) and resolve all findings (see `.agents/skills/pre-pr-review/SKILL.md`):

1. **Run Local SonarQube Checks on Changed Files**:
   - Secrets scan: `& "$env:LOCALAPPDATA\sonarqube-cli\bin\sonar.exe" analyze secrets <changed-files>`
   - File quality analysis: Run `sonar-analyze` (`mcp__sonarqube__analyze_code_snippet` with `SONARQUBE_FORCE_LOCAL_ANALYSIS=true`) on each changed file (`git diff --name-only master...HEAD`), and check `& "$env:LOCALAPPDATA\sonarqube-cli\bin\sonar.exe" list issues -p jorjbotezat_InboxHero`.
2. **Fix Before PR**: Resolve all reported SonarQube issues and convention checks, verify `dotnet test` and `npm --prefix src/Web/InboxHero.Web run build`, and only then create the PR.
3. **Zero-Warnings PR Gate (`.agents/rules/sonarcloud-maintainability.md`)**: Every PR must resolve **ALL** SonarCloud findings — including **INFO / Maintainability / Roslyn `IDE*` & `CA*` / TypeScript / GitHub Actions** warnings (`& "$env:LOCALAPPDATA\sonarqube-cli\bin\sonar.exe" api get "/api/issues/search?componentKeys=jorjbotezat_InboxHero&pullRequest=<PR>&resolved=false&ps=100"`), not just Quality Gate blockers. Target **0 open issues**, Maintainability **A**, **0.0%** new duplication, **`>= 80%`** new coverage, concise methods (`<= 25` lines target, `<= 50` hard limit via `S138`), low cognitive complexity (`S3776`), shared abstraction reuse, and modern C# 15 / Angular 22 idioms.

---

## 4. CI, SonarCloud Quality Gate & Shared Abstractions

1. **GitHub Actions (`.github/workflows/`)**:
   - Always pin third-party actions to **full 40-character commit SHAs** with a `# vX.Y` comment (Sonar `githubactions:S7637`).
   - Use **tokenless OIDC** (`SonarSource/sonarqube-auth-action` + `id-token: write`) and `ubuntu-latest` (1x minutes).
   - Build & test against `InboxHero.Backend.slnf` (keeps `InboxHero.Web.esproj` in `InboxHero.sln` for Visual Studio while excluding it from CI NuGet restore).
   - To avoid `AZFW0108` in `Azure.Functions.Sdk`, restore `InboxHero.Backend.slnf` first, then explicitly `dotnet restore` both `InboxHero.AzureFunctions.csproj` and `InboxHero.CampaignService.AzureFunctions.csproj`, then `dotnet build ... --no-restore`.
2. **Code Style & SonarCloud Quality Gate (`>= 80%` New Coverage)**:
   - **C#**: Group `using` directives with blank lines (`System.*` first, `IDE0055`), prefer collection expressions `[.. ...]` (`IDE0305`), range syntax `s[1..]` (`IDE0057`), and unbound generic `nameof(Type<>)` (`IDE0340`). Add unit tests for every newly created/extracted shared or infrastructure helper so PR `new_coverage` stays `>= 80%`.
   - **TypeScript / Angular**: Always mark intentionally unawaited Promises (such as `router.navigate(...)` / `router.navigateByUrl(...)`) with `void` (Sonar `typescript:S9383`).
3. **Reuse Shared Helpers Instead of Duplicating**:
   - **Backend (`InboxHero.Shared`)**: `RelationalOutboxProcessorBase<TContext>`, `ChannelSubscriberHub<TKey, TItem>` (SSE fan-out), `AzureBlobTextStorageHelper`, `BatchKafkaConsumerBase`, `InboxHero.Shared.Exports` (`ExportJobCoordinator`, `ExportBlobStorage`, `ExportDownloadSigner`, `CsvExportWriter`), `ValidHtmlAttribute` / `ValidJsonAttribute`.
   - **Frontend (`src/Web/InboxHero.Web/src/app/`)**: `shared/exports/export-runner.service.ts`, `shared/utils/form-dialog.util.ts`, `shared/utils/pagination.util.ts`, `shared/utils/route-navigation.util.ts`, and `features/templates/template-publish.util.ts`.

