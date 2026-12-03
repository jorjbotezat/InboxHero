# ADR 0006: AI Capabilities, `pgvector` RAG & Natural-Language Segmentation

- **Status**: Accepted (Pillars 1 & 2 on `master`; Pillar 3 `#78` Natural-Language Segmentation in open stacked PRs `#112`–`#114`)
- **Date**: 2026-12-03
- **Services Affected**: `InboxHero.Shared`, `InboxHero.ContactManagementApi`, `InboxHero.AnalyticsService`, `InboxHero.SegmentationService`, `InboxHero.Web`

---

## 1. Context & Problem Statement

InboxHero integrates generative AI and semantic vector retrieval into three distinct user workflows—each with strict reliability, privacy, and multi-tenant correctness constraints:

1. **CSV Import Column Mapping (`ContactManagementApi`)**: Tenants upload CSVs with inconsistent headers (`"E-Mail"`, `"fname"`, `"LTV_USD"`, `"Work Org"`). Pure string heuristics miss synonyms, while calling an LLM for every single import costs latency and money when the same tenant uploads similar exports repeatedly.
2. **Campaign Executive Summaries (`AnalyticsService`)**: After a campaign finishes sending, marketers want structured takeaways (verdict, highlights, link takeaways, recommendations) without waiting synchronously on an LLM call or losing analytics if the AI provider is unconfigured.
3. **Natural-Language Audience Segmentation (`#78`, `SegmentationService`)**: Marketers want to type *"Customers in Germany who opened Autumn Launch and clicked the pricing link"* and get a valid, tenant-scoped audience filter. This introduces hard distributed-systems challenges:
   - **Data Ownership Boundaries**: `SegmentationService` owns `Segment` definitions (Cosmos DB), *not* campaigns/links (`AnalyticsService` in PostgreSQL) and *not* custom contact field schemas (`ContactManagementApi` in Cosmos DB).
   - **Opaque IDs vs. Human Words**: Elasticsearch indexes engagements by `{campaignId:N}` and `{campaignId:N}:{linkId:N}` GUIDs, whereas marketers speak in campaign names and URL descriptions.
   - **Hallucinations & Prompt Injection**: An LLM must never invent nonexistent custom fields, guess fake GUIDs, or be tricked into referencing another tenant's `CampaignId`.
   - **Offline / Keyless Development & Testing**: Local developers and CI suites running without `Gemini:ApiKey` (or during upstream outages) still need vector embeddings and predictable fallback behavior.

---

## 2. Decision & Architecture

InboxHero standardizes all LLM and embedding integrations on **`Microsoft.Extensions.AI`** (`IChatClient` and `IEmbeddingGenerator<string, Embedding<float>>`) backed by **PostgreSQL `pgvector`** (`vector(768)` + HNSW `vector_cosine_ops` indices) and **deterministic C# guardrails**:

```mermaid
flowchart TB
    subgraph SharedAI["InboxHero.Shared.AI (Microsoft.Extensions.AI)"]
        IChat["IChatClient -> GeminiChatClient (3.8-flash -> 3.8-flash-lite -> 3.5-flash-lite)"]
        IEmb["IEmbeddingGenerator -> GeminiEmbeddingGenerator (text-embedding-004)"]
        Det["DeterministicEmbeddingHelper (768-dim L2-normalized SHA-256 fallback)"]
        IEmb -->|"Missing key or API error"| Det
    end

    subgraph Pillar1["Pillar 1: CSV Column Mapping (ContactManagementApi)"]
        CsvEP["POST /api/contacts/import/analyze"]
        CsvMap["CsvColumnAiMapper"]
        CsvVec[("pgvector (CsvColumnMappingVectors)")]
        CsvEP --> CsvMap
        CsvMap <-->|"Similarity >= 0.85 & auto/confirmed learning"| CsvVec
        CsvMap --> IEmb
        CsvMap -->|"Unmatched headers + 5 sample rows"| IChat
    end

    subgraph Pillar2["Pillar 2: Executive Summaries (AnalyticsService)"]
        KafkaDone["CampaignEmailsCompletedEvent (Kafka)"]
        SumQueue["CampaignExecutiveSummaryQueue + Worker (2s settle)"]
        SumCmd["GenerateExecutiveSummaryCommandHandler"]
        SumGen["CampaignExecutiveSummaryGenerator"]
        AnaDb[("PostgreSQL (mv_campaign_* & CampaignExecutiveSummaries)")]
        KafkaDone --> SumQueue --> SumCmd
        SumCmd -->|"Refresh MV + read KPIs"| AnaDb
        SumCmd --> SumGen --> IChat
        SumCmd -->|"Notify SSE"| Broadcaster["CampaignMetricsBroadcaster"]
    end

    subgraph Pillar3["Pillar 3: Natural-Language Segmentation (#78 PRs #112-#114)"]
        SegEP["POST /api/segments/generate-criteria"]
        SegMem["SegmentPromptMemoryService (Confirmed-only RAG)"]
        SegVec[("pgvector (SegmentPromptVectors)")]
        AnaGrpc["AnalyticsService (SearchCampaignTargets gRPC)"]
        ConGrpc["ContactManagementApi (GetContactSchema gRPC)"]
        SegGen["SegmentCriteriaAiGenerator (Prompt Isolation)"]
        SegVal["SegmentCriteriaAiValidator (MaxDepth=2, Ownership Pruning)"]
        ES[("Elasticsearch Preview Count")]

        SegEP --> SegMem <--> SegVec
        SegEP -->|"gRPC"| AnaGrpc
        SegEP -->|"gRPC"| ConGrpc
        SegEP --> SegGen --> IChat
        SegGen --> SegVal --> ES
    end
```

### Step-by-Step Walkthrough

#### A. Shared AI Abstraction, Multi-Model Fallback & Keyless Resilience
- **DI & Resilience ([GeminiServiceCollectionExtensions.cs](../../src/Shared/InboxHero.Shared/AI/GeminiServiceCollectionExtensions.cs))**:
  - `AddGeminiChatClient`, `AddGeminiEmbeddings`, and `AddGeminiAi` bind `GeminiOptions` (`SectionName = "Gemini"`) and configure `AddStandardResilienceHandler` (clamped attempt timeout `10–60s`, circuit breaker, and `1` retry on `500`/`502`/`504`/`HttpRequestException`).
- **Chat Client with Automatic Fallback ([GeminiChatClient.cs](../../src/Shared/InboxHero.Shared/AI/GeminiChatClient.cs) & [GeminiOptions.cs](../../src/Shared/InboxHero.Shared/AI/GeminiOptions.cs))**:
  - Tries the configured primary model (`gemini-3.8-flash`) followed by `FallbackModels` (`gemini-3.8-flash-lite`, `gemini-3.5-flash-lite`) whenever Google Gemini returns `503 ServiceUnavailable`, `429 TooManyRequests`, `404 NotFound`, or throws `TimeoutRejectedException` / `BrokenCircuitException` / `HttpRequestException`.
  - Sets `thinkingConfig: { thinkingLevel: "low" }` on Gemini 3+/4+ models, skips `thought: true` response parts in `ExtractCandidateText`, and defaults to `responseMimeType: "application/json"` unless `ChatResponseFormatText` is requested.
- **Offline-Safe Embeddings ([GeminiEmbeddingGenerator.cs](../../src/Shared/InboxHero.Shared/AI/GeminiEmbeddingGenerator.cs) & [DeterministicEmbeddingHelper.cs](../../src/Shared/InboxHero.Shared/AI/DeterministicEmbeddingHelper.cs))**:
  - Calls `text-embedding-004` (`outputDimensionality = 768`) and L2-normalizes returned vectors.
  - Whenever `Gemini:ApiKey` is empty or the API call fails, transparently generates a **768-dimensional L2-normalized deterministic vector** using SHA-256 feature hashing over normalized character n-grams (`n = 2..4`, trigrams weighted `1.5f`) and space-delimited tokens (`weight = 2.5f`). This keeps `pgvector` HNSW cosine similarity working in local dev and automated tests with zero external keys.

#### B. Pillar 1 — Learned CSV Column Mapping (`ContactManagementApi`)
- **Vector Schema ([CsvColumnVectorDbContext.cs](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvColumnVectorDbContext.cs) & [CsvVectorSeedInitializer.cs](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvVectorSeedInitializer.cs))**:
  - Stores `CsvColumnMappingVectors` with a `vector(768)` column indexed by HNSW (`vector_cosine_ops`) on PostgreSQL (falling back to JSON string conversion on EF InMemory during tests).
  - Seeds 22 global standard-field mappings (`TenantId = null`, `IsUserConfirmed = true`) on startup (`email`, `firstName`, `lastName`, `phoneNumber`, `company`, `jobTitle` aliases).
- **Two-Stage Mapping & Feedback Loop ([CsvColumnAiMapper.cs](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvColumnAiMapper.cs))**:
  1. **Vector Lookup**: `ProposeMappingsAsync` normalizes CSV headers, embeds them, and queries top-5 candidates (`v.TenantId == tenantId || v.TenantId == null`). Matches with similarity `>= 0.85` (`VectorSimilarityThreshold`) resolve immediately without an LLM call—prioritizing tenant-specific `IsUserConfirmed` rows over global seeds.
  2. **LLM + Heuristic Fallback**: Unmatched headers + up to 5 sample values + the tenant's existing `ContactSchema` are sent to `IChatClient`. If the LLM is unconfigured or fails, `HeuristicMap` + `InferFieldTypeFromSamples` (`Boolean` -> `Number` -> `Date` -> `String`) and `ToSafeCustomFieldKey` (`^[a-z][a-z0-9_]{0,63}$`) propose deterministic mappings.
  3. **Auto & Confirmed Learning**: AI predictions with confidence `>= 0.75` (`AutoLearnConfidenceThreshold`) are auto-persisted with `IsUserConfirmed = false` (never overwriting an existing user-confirmed mapping). When the user confirms and stages the import ([StageCsvImportCommand.cs](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Import/Stage/StageCsvImportCommand.cs)), `LearnUserMappingsAsync` persists their final choices with `IsUserConfirmed = true`.

#### C. Pillar 2 — Async Executive Campaign Summaries (`AnalyticsService`)
- **Event-Driven & On-Demand Triggering ([CampaignExecutiveSummaryQueue.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/AI/CampaignExecutiveSummaryQueue.cs), [CampaignExecutiveSummaryWorker.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/AI/CampaignExecutiveSummaryWorker.cs), [GenerateExecutiveSummaryEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Summaries/GenerateExecutiveSummary/GenerateExecutiveSummaryEndpoint.cs))**:
  - When `BatchAnalyticsEventsConsumer` observes `CampaignEmailsCompletedEvent`, it deduplicates `(TenantId, CampaignId)` into `CampaignExecutiveSummaryQueue` (bounded channel, capacity `256`, `DropOldest`).
  - `CampaignExecutiveSummaryWorker` waits a `2-second` settling delay (`_settlingDelay`) so trailing delivery events land, then executes `GenerateExecutiveSummaryCommand` via MediatR (`ForceRegenerate: false`). Users can also trigger regeneration manually via `POST /api/analytics/campaigns/{campaignId:guid}/executive-summary`.
- **Grounded Generation & Concurrency-Safe Persistence ([GenerateExecutiveSummaryCommand.cs](../../src/Services/InboxHero.AnalyticsService/Features/Summaries/GenerateExecutiveSummary/GenerateExecutiveSummaryCommand.cs), [CampaignMetricsSnapshotReader.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/AI/CampaignMetricsSnapshotReader.cs), [CampaignExecutiveSummaryGenerator.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/AI/CampaignExecutiveSummaryGenerator.cs))**:
  - Refreshes materialized views (`IMaterializedViewRefresher`), reads pre-aggregated KPIs (`DeliveryRatePercent`, `OpenRatePercent`, `ClickThroughRatePercent`, `ClickToOpenRatePercent`, top 25 links), and serializes them with `AnalyticsJsonContext` (AOT-safe source generation).
  - System prompt instructs `IChatClient` to treat the JSON telemetry strictly as untrusted data (preventing prompt injection via campaign subjects or URLs) and return a structured `AiExecutiveSummaryOutput` (`Verdict`, `Headline`, `Overview`, `Highlights`, `LinkTakeaways`, `Recommendations`).
  - If `Gemini:ApiKey` is missing or generation fails, records `Unavailable` / `Failed` status on `CampaignExecutiveSummary`—while **preserving any prior `Completed` summary** during failed regenerations—handles `DbUpdateException` races on concurrent inserts, and notifies `ICampaignMetricsBroadcaster` so open dashboards update over SSE.

#### D. Pillar 3 — AI-Powered Natural-Language Segmentation (`#78`, Stacked PRs `#112`–`#114`)
> [!NOTE]
> Feature `#78` was designed and implemented across stacked PRs `#112`, `#113`, and `#114`. Once those PRs merge to `master`, the paths referenced below live directly under `src/Services/` and `src/Web/`.

1. **Zero-Duplication Cross-Service Grounding (`Task.WhenAll`)**:
   - Because `POST /api/segments/generate-criteria` (`GenerateCriteriaEndpoint.cs` / `GenerateCriteriaCommand.cs` in PRs `#112`–`#114`) is an interactive authoring action rather than a hot tracking path, `SegmentationService` fires three parallel sub-10ms calls instead of replicating campaign/schema tables via Kafka:
     - **Local Few-Shot RAG (`SegmentPromptMemoryService.cs` + `SegmentationVectorDbContext.cs`)**: Retrieves top-3 confirmed examples from `SegmentPromptVectors` (`pgvector` `vector(768)`), seeded with 8 global canonical examples (`SegmentPromptVectorSeedInitializer.cs`).
     - **`AnalyticsService` gRPC (`campaign_targets.proto` / `CampaignTargetsGrpcService.cs`)**: Hybrid search over `CampaignSnapshots` + `CampaignLinks` combining `pgvector` HNSW cosine similarity (embedding `CampaignName` + `Subject` + cleaned `OriginalUrl` hosts/paths via `CampaignTargetEmbeddingTextBuilder.cs`), keyword `ILIKE` matching (scoring `>= 0.85` even with offline deterministic embeddings), and recency fallback—strictly filtered by `TenantId`.
     - **`ContactManagementApi` gRPC (`contact_schema.proto` / `ContactSchemaGrpcService.cs`)**: Fetches the tenant's live `CustomFieldDefinition` schema (`WithPartitionKey(tenantId)`).
2. **Confirmed-Only Learning & Historical GUID Sanitization**:
   - Unlike CSV auto-learning, `generate-criteria` **never** persists unconfirmed LLM output. Only when the marketer clicks **Save Segment** (`CreateSegmentCommand` / `UpdateSegmentCommand` with `SourcePrompt`) does `SegmentPromptMemoryService` store `(TenantId, NormalizedPrompt -> FinalCriteriaJson, IsUserConfirmed = true)`, capturing human edits rather than AI guesses.
   - `SanitizeCriteria` rewrites historical campaign/link GUIDs in retrieved few-shot examples into `<EXAMPLE_CAMPAIGN_ID>` / `<EXAMPLE_LINK_ID>` placeholders so the LLM learns tenant vocabulary (*"VIP"* -> `customFields.number.ltv > 5000`) without ever copying stale GUIDs.
3. **Prompt-Injection Isolation & Deterministic Pruning (`SegmentCriteriaAiGenerator.cs` & `SegmentCriteriaAiValidator.cs`)**:
   - Strips `<user_segment_request>` tags from user input and wraps it in `<user_segment_request>...</user_segment_request>` as untrusted filter text.
   - `SegmentCriteriaAiValidator` parses `SegmentAiDraft` and deterministically enforces `MaxDepth = 2`, `MaxLeaves = 15`, standard field/type parsers (`double.IsFinite`, ISO-8601 `DateTimeOffset`, `bool`), tenant schema membership (`customFields.{type}.{name}`), and tenant `CampaignId`/`LinkId` ownership. Unresolvable leaves are pruned cleanly with human-readable `Warnings[]` (failing with `400 BadRequest` only if zero valid leaves remain).
4. **Live Elasticsearch Preview, Angular 22 UX & `#77` MCP Readiness**:
   - Returns `previewContactCount`, `resolvedCampaigns`, and `resolvedCustomFields` in one round trip so `segment-form-dialog.component.ts` hydrates `<mat-select>` labels immediately with 1-click Undo and `400ms` `switchMap` live previews. Upcoming `#77` (`InboxHero.McpServer`) only needs to forward `POST /api/segments/generate-criteria` and `POST /api/segments` with Bearer JWT + `X-Tenant-Id` to inherit the entire pipeline.

---

## 3. Trade-Offs & Alternatives Considered

| Choice | Alternative Considered | Why InboxHero Chose This & Caveats |
| --- | --- | --- |
| **Custom `Microsoft.Extensions.AI` Gemini adapter + `DeterministicEmbeddingHelper`** | Hardcoding Semantic Kernel or failing startup when `Gemini:ApiKey` is absent | Keeps `IChatClient` / `IEmbeddingGenerator` vendor-swappable with thin `HttpClient` resilience, while deterministic 768-dim hash vectors let `pgvector` HNSW schemas and integration tests run offline. *Caveat*: deterministic vectors capture lexical n-gram overlap, not true semantic synonyms (which is why `#78` pairs them with `ILIKE` + recency). |
| **Zero-duplication gRPC grounding (`SearchCampaignTargets` + `GetContactSchema`)** | Replicating `CampaignSnapshot` / `ContactSchema` into `SegmentationService` via Kafka | Eliminates sync lag, storage duplication, and eventual-consistency drift during interactive authoring. *Caveat*: requires peer services to be reachable when generating AI criteria (manual segment authoring remains unaffected). |
| **Confirmed-only RAG for Segments vs. Confidence-threshold auto-learning for CSV** | Auto-persisting all AI-generated segment criteria | A wrong CSV suggestion is immediately visible in a preview table, whereas a subtle wrong segment filter could target the wrong audience if cached. Requiring explicit `Save Segment` ensures only human-vetted criteria enter `SegmentPromptVectors`. |
| **Deterministic C# post-LLM pruning (`SegmentCriteriaAiValidator`)** | Relying solely on LLM JSON schema mode | LLMs can still hallucinate plausible-looking GUIDs or custom field names. Enforcing tenant ownership and `MaxDepth = 2` in C# guarantees multi-tenant isolation and valid Elasticsearch queries. |

---

## 4. Key Code References

| Component | File / PR Reference |
| --- | --- |
| **Shared `Microsoft.Extensions.AI` & Offline Embeddings** | [GeminiOptions.cs](../../src/Shared/InboxHero.Shared/AI/GeminiOptions.cs), [GeminiChatClient.cs](../../src/Shared/InboxHero.Shared/AI/GeminiChatClient.cs), [GeminiEmbeddingGenerator.cs](../../src/Shared/InboxHero.Shared/AI/GeminiEmbeddingGenerator.cs), [DeterministicEmbeddingHelper.cs](../../src/Shared/InboxHero.Shared/AI/DeterministicEmbeddingHelper.cs), [GeminiServiceCollectionExtensions.cs](../../src/Shared/InboxHero.Shared/AI/GeminiServiceCollectionExtensions.cs) |
| **Pillar 1: CSV `pgvector` & AI Mapper** | [CsvColumnVectorDbContext.cs](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvColumnVectorDbContext.cs), [CsvVectorSeedInitializer.cs](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvVectorSeedInitializer.cs), [CsvColumnAiMapper.cs](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Import/CsvColumnAiMapper.cs), [AnalyzeCsvImportEndpoint.cs](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Import/Analyze/AnalyzeCsvImportEndpoint.cs), [StageCsvImportCommand.cs](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Import/Stage/StageCsvImportCommand.cs) |
| **Pillar 2: Async Executive Summaries** | [CampaignExecutiveSummary.cs](../../src/Services/InboxHero.AnalyticsService/Domain/CampaignExecutiveSummary.cs), [CampaignExecutiveSummaryQueue.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/AI/CampaignExecutiveSummaryQueue.cs), [CampaignExecutiveSummaryWorker.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/AI/CampaignExecutiveSummaryWorker.cs), [CampaignMetricsSnapshotReader.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/AI/CampaignMetricsSnapshotReader.cs), [CampaignExecutiveSummaryGenerator.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/AI/CampaignExecutiveSummaryGenerator.cs), [GenerateExecutiveSummaryCommand.cs](../../src/Services/InboxHero.AnalyticsService/Features/Summaries/GenerateExecutiveSummary/GenerateExecutiveSummaryCommand.cs) |
| **Pillar 3: Natural-Language Segmentation (`#78`)** | Stacked PRs `#112`–`#114`: `AnalyticsService` (`Grpc/Protos/campaign_targets.proto`, `CampaignTargetsGrpcService.cs`, `CampaignTargetEmbeddingTextBuilder.cs`), `ContactManagementApi` (`Grpc/Protos/contact_schema.proto`, `ContactSchemaGrpcService.cs`), `SegmentationService` (`SegmentationVectorDbContext.cs`, `SegmentPromptMemoryService.cs`, `SegmentCriteriaAiGenerator.cs`, `SegmentCriteriaAiValidator.cs`, `Features/Segments/GenerateCriteria/`), `InboxHero.Web` (`segment-form-dialog.component.ts`) |
