# InboxHero — Improvement Audit (Refreshed)

Compared against `.github/skills` and current codebase state on `master`.

Legend: ✅ Already done | 🔧 Fix now | ⏳ Future / larger refactor

---

## 1. Project Structure & Build

| # | Item | Status | Detail |
|---|------|--------|--------|
| 1.1 | `global.json` | ✅ | Pins SDK 10.0.102 |
| 1.2 | `.config/dotnet-tools.json` | 🔧 | **Missing.** No local tool manifest. CI can't `dotnet tool restore`. |
| 1.3 | `TreatWarningsAsErrors` | ✅ | Enabled |
| 1.4 | `LangVersion latest` | ✅ | Set |
| 1.5 | `EnforceCodeStyleInBuild` | ✅ | Enabled |
| 1.6 | SourceLink | ✅ | Configured |
| 1.7 | `.sln` + `.slnx` coexist | 🔧 | **Both `InboxHero.sln` and `InboxHero.slnx` exist.** This causes detection conflicts. Delete the legacy `.sln`. |
| 1.8 | Duplicate `.csproj` props | 🔧 | `InboxHero.Shared.Aspire.csproj` still declares `<TargetFramework>`, `<ImplicitUsings>`, `<Nullable>` — all inherited from `Directory.Build.props`. |
| 1.9 | Shared version variable drift | 🔧 | `Google.Protobuf` is `3.33.5` but `$(ProtobufVersion)` is `3.33.4`. `Grpc.Tools` is `2.78.0` but `$(GrpcVersion)` is `2.76.0`. `Aspire.Elastic.Clients.Elasticsearch` is hardcoded `13.1.0` instead of using `$(AspireVersion)`. Either update the variables or use them consistently. |

---

## 2. Code Quality & Type Design

| # | Item | Status | Detail |
|---|------|--------|--------|
| 2.1 | Sealed classes | ✅ | `Contact`, `EmailAddress`, event handlers, DbContexts all sealed |
| 2.2 | Records for DTOs | ✅ | `CachedContact`, `ContactSearchDocument`, `OutboxEnvelope` are records |
| 2.3 | `OutboxMessage` not sealed | 🔧 | `OutboxMessage` is a plain `class` — should be `sealed class`. |
| 2.4 | Magic strings in AzureFunctions | 🔧 | `SyncTenantContactsToElasticSearchFunction` hardcodes `"InboxHero.ContactsApi"`, `"Contacts"`, `"contacts"` (index name). These should use `ResourceNames.CosmosDatabase.Contacts`, `ResourceNames.CosmosContainer.Contacts`, and a constant for the ES index. The shared constants already exist in `InboxHero.Shared.Aspire`. |
| 2.5 | `EmailTemplateService` hardcoded connection string | 🔧 | `Program.cs` line 21: `new BlobServiceClient(builder.Configuration.GetConnectionString("inboxHero-template-storage"))` — should use `ResourceNames.TemplateStorage`. |

---

## 3. DI Organization

| # | Item | Status | Detail |
|---|------|--------|--------|
| 3.1 | ContactManagementApi | ⏳ | `Program.cs` is still flat (~50 lines of inline registrations). DI extension methods were created previously but appear to have been reverted. Consider re-introducing `AddContactManagementInfrastructure()` / `AddContactManagementServices()` / `AddContactManagementEventing()`. |
| 3.2 | Other services | ⏳ | `SegmentationService`, `CampaignService`, `EmailTemplateService` all follow the same flat `Program.cs` pattern. Same opportunity. |

---

## 4. Configuration Validation

| # | Item | Status | Detail |
|---|------|--------|--------|
| 4.1 | `ValidateOnStart()` | ⏳ | No service uses `IOptions<T>` with `.ValidateDataAnnotations().ValidateOnStart()`. Connection strings are read via `GetConnectionString()!` with null-forgiving operator — a misconfigured deployment will crash deep in startup, not at config validation time. |

---

## 5. Kafka / Messaging

| # | Item | Status | Detail |
|---|------|--------|--------|
| 5.1 | DLQ support | ✅ | `KafkaEventsHandler` now has DLQ producer, retry headers, max attempts |
| 5.2 | Idempotency | ✅ | In-memory `IdempotencyStore` with TTL eviction |
| 5.3 | SQL Outbox processor | ✅ | `SqlOutboxProcessor<T>` + `SqlOutboxCleaner<T>` for SQL Server services |
| 5.4 | `CancellationToken` propagation | ✅ | Properly threaded through |

---

## 6. Serialization

| # | Item | Status | Detail |
|---|------|--------|--------|
| 6.1 | STJ source generators | ✅ | `JsonSerializerContext` added per service and shared Contracts. Wired into ASP.NET Core HTTP JSON pipeline via `ConfigureHttpJsonOptions`. |

---

## 7. Testing

| # | Item | Status | Detail |
|---|------|--------|--------|
| 7.1 | Integration test project | ⏳ | No test projects in the solution. Scaffold `tests/InboxHero.IntegrationTests` with Aspire testing fixture. |

---

## Summary — What to Fix Now (🔧)

| # | Fix | Effort |
|---|-----|--------|
| 1.2 | Add `.config/dotnet-tools.json` | 1 min |
| 1.7 | Delete `InboxHero.sln` (keep `.slnx` only) | 1 min |
| 1.8 | Remove duplicate props from `InboxHero.Shared.Aspire.csproj` | 1 min |
| 1.9 | Fix version variable drift in `Directory.Packages.props` | 2 min |
| 2.3 | Seal `OutboxMessage` | 1 min |
| 2.4 | Replace magic strings in `SyncTenantContactsToElasticSearchFunction` | 5 min |
| 2.5 | Use `ResourceNames.TemplateStorage` in `EmailTemplateService` | 1 min |
