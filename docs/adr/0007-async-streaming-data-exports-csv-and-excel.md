# ADR 0007: Asynchronous Streaming Data Exports (CSV & Excel)

- **Status**: Accepted
- **Date**: 2026-12-03
- **Services Affected**: `InboxHero.Shared`, `InboxHero.ApiGateway`, `InboxHero.ContactManagementApi`, `InboxHero.SegmentationService`, `InboxHero.AnalyticsService`, `InboxHero.Web`

---

## 1. Context & Problem Statement

Marketers and analysts regularly export entire contact directories, dynamic segment audiences, and detailed per-campaign telemetry (sent/failed recipients, opens, clicks, link summaries). At InboxHero's target scale (**100,000+ contacts or analytics events per export**), synchronous HTTP file-download endpoints (`GET /.../export` returning `200 OK` file stream) break down in four ways:

1. **Gateway & Browser Timeouts**: YARP reverse proxy, load balancers, and browser HTTP requests time out if generating a 100k-row CSV or multi-sheet `.xlsx` takes more than 30–100 seconds.
2. **Memory Spikes (OOM Risk)**: Materializing `List<Contact>` or an in-memory DOM workbook (`ClosedXML` / `EPPlus` DOM) across concurrent tenant exports causes multi-gigabyte Gen2 heap spikes.
3. **Lack of Progress Feedback**: Long synchronous spinners give users no indication whether an export has processed 500 or 95,000 rows, leading to duplicate clicks.
4. **Insecure Browser Downloads**: Native browser `<a download>` triggers cannot attach an `Authorization: Bearer` header or `X-Tenant-Id` header—meaning either authenticated downloads require awkward JS `Blob` buffering in browser RAM (crashing tabs on huge files) or raw URLs risk leaking cross-tenant exports.

---

## 2. Decision & Architecture

InboxHero implements a shared, streaming **Asynchronous Export Pipeline** in `InboxHero.Shared.Exports` backed by bounded `Channel<T>` queues, cursor-based data streaming, **Azure Blob Storage**, **SSE progress streaming**, **HMAC-SHA256 signed download URLs**, and automated **TTL blob cleanup**:

```mermaid
sequenceDiagram
    autonumber
    actor User as "User (Angular 22)"
    participant Web as "ExportRunnerService"
    participant Service as "Domain Service (Contacts / Segments / Analytics)"
    participant Coord as "ExportJobCoordinator (ChannelSubscriberHub)"
    participant Worker as "Background Export Worker"
    participant Source as "ES PIT / Cosmos / PostgreSQL"
    participant Blob as "ExportBlobStorage (Azure Blob)"
    participant Gateway as "InboxHero.ApiGateway (/api/exports/.../download)"

    User->>Web: Clicks Export CSV / Excel
    Web->>Service: POST /api/.../export/{csv|excel}
    Service->>Coord: CreateJob(tenantId) -> Status: Queued
    Service->>Worker: Enqueue work item into bounded Channel
    Service-->>Web: 202 Accepted { jobId }
    Web->>Service: GET /api/.../exports/{jobId}/stream (Accept: text/event-stream)
    Service->>Coord: SubscribeAsync(tenantId, jobId)
    Coord-->>Web: SSE export-progress (Queued)

    loop Chunked Streaming (1000-2000 rows)
        Worker->>Source: Read next cursor batch (ES PIT search_after / Keyset ID)
        Worker->>Blob: Stream formatted rows (CsvExportWriter / OpenXmlWriter)
        Worker->>Coord: UpdateProgress(processedRows, totalRows)
        Coord-->>Web: SSE export-progress (Processing)
    end

    Worker->>Coord: MarkCompleted(fileName, bytes, HMAC downloadUrl, expiresAt)
    Coord-->>Web: SSE export-progress (Completed)
    Web->>User: Triggers browser file download to downloadUrl
    User->>Gateway: GET /api/exports/{area}/{jobId}/download?tenantId=...&expires=...&sig=...
    Gateway->>Gateway: ExportDownloadSigner.Verify (FixedTimeEquals + TTL)
    Gateway->>Blob: OpenReadAsync(tenantId/area/jobId/fileName)
    Blob-->>User: 200 OK FileStreamHttpResult
```

### Step-by-Step Walkthrough

#### A. Job Creation, Bounded Queuing & Shared SSE Progress
- **Start Endpoints (`202 Accepted`)**:
  - Contacts CSV: `POST /api/contacts/export/csv` ([StartContactsExportEndpoint.cs](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Export/Start/StartContactsExportEndpoint.cs)).
  - Segment CSV: `POST /api/segments/{segmentId:guid}/export/csv` ([StartSegmentExportEndpoint.cs](../../src/Services/InboxHero.SegmentationService/Features/Segments/Export/Start/StartSegmentExportEndpoint.cs)).
  - Campaign Excel: `POST /api/analytics/campaigns/{campaignId:guid}/export/excel` ([StartCampaignExcelExportEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Exports/StartCampaignExcel/StartCampaignExcelExportEndpoint.cs)).
  - Each creates an `ExportJobSnapshot` in `ExportJobCoordinator`, enqueues a work item into a bounded `Channel<T>` (`BoundedChannelFullMode.Wait`, `SingleReader = true`), and returns `202 Accepted` with the SSE stream path.
- **Real-Time Progress Hub ([ExportJobCoordinator.cs](../../src/Shared/InboxHero.Shared/Exports/ExportJobCoordinator.cs) & [ExportEndpointHelpers.cs](../../src/Shared/InboxHero.Shared/Exports/ExportEndpointHelpers.cs))**:
  - Keyed by `(TenantId, JobId)` in Redis (`inboxhero:exports:{area}:job:{tenantId:N}:{jobId:N}`, `24h` TTL) with a bounded FIFO/TTL in-memory fallback (`RedisSnapshotStore`) and backed by `ChannelSubscriberHub<(Guid, Guid), ExportJobSnapshot>` + `RedisChannelBackplane`.
  - `SubscribeAsync` attaches to the live hub *and* emits the current snapshot first, terminating the SSE stream automatically once `Status` reaches a terminal state (`Completed`, `Failed`, or `Expired`).
  - All three stream endpoints (`StreamContactsExportEndpoint`, `StreamSegmentExportEndpoint`, `StreamCampaignExportEndpoint`) delegate to `ExportEndpointHelpers.StreamSnapshotsAsync(..., eventType: "export-progress")`.

#### B. Memory-Bounded Streaming Readers & Writers
- **Contacts CSV ([ContactsCsvExportWorker.cs](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Export/ContactsCsvExportWorker.cs) & [ElasticsearchContactsExportReader.cs](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Export/ElasticsearchContactsExportReader.cs))**:
  - Opens an Elasticsearch **Point-in-Time (PIT)** (`KeepAlive = "2m"`) on `contacts-{tenantId:N}` and pages via `search_after` sorted by `_shard_doc` in batches of `1000` (clamped max `2000`), avoiding Elasticsearch's `10,000`-document deep-pagination limit (`from + size`) and ensuring a consistent snapshot even while contacts are edited. Always closes the PIT in `finally`.
  - Dynamically loads sorted custom fields from `ContactSchemas` (`WithPartitionKey(tenantId)`) so tenant custom columns appear alongside standard contact columns.
- **Segment CSV ([SegmentCsvExportWorker.cs](../../src/Services/InboxHero.SegmentationService/Infrastructure/Exports/SegmentCsvExportWorker.cs))**:
  - Loads the `Segment` (`WithPartitionKey(item.TenantId)`), obtains `GetContactCountAsync` for progress percentage calculation, and streams matching contacts in `1000`-row batches via `ISegmentSearchService.StreamContactsAsync`, updating progress every batch.
- **CSV Streaming & Formula-Injection Protection ([CsvExportWriter.cs](../../src/Shared/InboxHero.Shared/Exports/CsvExportWriter.cs) & [CountingWriteStream.cs](../../src/Shared/InboxHero.Shared/Exports/CountingWriteStream.cs))**:
  - Writes directly to `ExportBlobStorage.OpenWriteAsync(...)` through `CountingWriteStream` (which tracks `BytesWritten` over non-seekable Azure Blob write streams with zero full-file buffering).
  - Emits a UTF-8 BOM (`encoderShouldEmitUTF8Identifier: true`) for clean Excel opening, RFC 4180 CRLF quoting, and **spreadsheet formula-injection neutralization** (prepending `'` to any cell starting with `=`, `+`, `-`, `@`, `\t`, or `\r`).
- **Multi-Sheet Campaign Excel ([CampaignExcelExportWorker.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/Exports/CampaignExcelExportWorker.cs) & [CampaignExcelWorkbookBuilder.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/Exports/CampaignExcelWorkbookBuilder.cs))**:
  - Builds a 5-sheet `.xlsx` workbook (`Overview`, `Recipients (Sent & Failed)`, `Email Opens`, `Link Clicks`, `Link Summary`) using **`OpenXmlWriter`** (forward-only SAX-style XML streaming instead of in-memory DOM nodes).
  - Streams `CampaignRecipients` and `AnalyticsEvents` from PostgreSQL in `ChunkSize = 2000` slices using **keyset cursor pagination** (`r.Id.CompareTo(cursor) > 0` / `string.Compare(e.Id, lastId) > 0`), eliminating `OFFSET` degradation at high page numbers.
  - Sanitizes every cell via [ExcelXmlSanitizer.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/Exports/ExcelXmlSanitizer.cs) (stripping invalid XML control characters, preserving valid surrogate pairs, and truncating at Excel's `32,767`-character cell limit).
  - Because ZIP/OpenXML packaging requires seeking to write the ZIP central directory, it streams to a temporary file (`Path.GetTempPath()`), uploads via `ExportBlobStorage.UploadFileAsync`, and deletes the temp file in `finally`.

#### C. Unified Gateway Download, HMAC Tokens & TTL Cleanup
- **Azure Blob Path Layout & Retention ([ExportBlobStorage.cs](../../src/Shared/InboxHero.Shared/Exports/ExportBlobStorage.cs))**:
  - Stores artifacts in container `exports` under `{tenantId:N}/{area}/{jobId:N}/{fileName}` with `PublicAccessType.None` and metadata `ExpiresAtUtc` set to `UtcNow + 24 hours` (`DefaultRetention`).
- **HMAC-Signed Download Tokens ([ExportDownloadSigner.cs](../../src/Shared/InboxHero.Shared/Exports/ExportDownloadSigner.cs) & [ExportDownloadEndpointExtensions.cs](../../src/Services/InboxHero.ApiGateway/Extensions/ExportDownloadEndpointExtensions.cs))**:
  - Signs `"{tenantId:N}|{area}|{jobId:N}|{fileName}|{expiresUnix}"` using `HMACSHA256` (`Exports:SigningSecret`) with a `15-minute` default TTL, returning `/api/exports/{area}/{jobId}/download?tenantId=...&fileName=...&expires=...&sig=...`.
  - `ApiGateway` exposes a single unified anonymous download route (`AddInboxHeroExportGateway`) routed straight to `ExportEndpointHelpers.HandleSignedDownloadAsync`, which validates `AllowedAreas` (`contacts`, `segments`, `analytics`), rejects path traversal in `fileName`, verifies expiry and constant-time HMAC equality (`CryptographicOperations.FixedTimeEquals`), and streams the blob directly via `TypedResults.File`.
- **Hourly Blob Cleanup ([ExpiredExportCleanupWorker.cs](../../src/Shared/InboxHero.Shared/Exports/ExpiredExportCleanupWorker.cs))**:
  - Hosted on `ApiGateway` (`AddInboxHeroExportGateway`) with `ExportBlobStorage.AllAreas` (`"*"`), waking hourly via `PeriodicTimer` to delete blobs whose `ExpiresAtUtc` metadata has elapsed.
- **Angular 22 Client ([export-runner.service.ts](../../src/Web/InboxHero.Web/src/app/shared/exports/export-runner.service.ts))**:
  - Calls `POST` to start the job, opens `ExportProgressDialogComponent`, reads the SSE stream via `fetch()` + `ReadableStream` `TextDecoder` (allowing `Authorization` and `X-Tenant-Id` headers that native `EventSource` cannot send!), retries transient network errors up to `3` times, and triggers a zero-memory native `<a download>` click once `Completed` arrives.

---

## 3. Trade-Offs & Alternatives Considered

| Choice | Alternative Considered | Why InboxHero Chose This & Caveats |
| --- | --- | --- |
| **Bounded `Channel<T>` workers + Redis-backed `ExportJobCoordinator`** | Distributed job orchestrator (Hangfire / Durable Functions) or polling table | Zero extra database tables or scheduler infrastructure while keeping job snapshots (`24h` TTL) and SSE progress fan-out shared across replicas via Redis (`inboxhero:exports:{area}:*`), with automatic bounded FIFO/TTL in-memory fallback when Redis is unconfigured or unavailable. |
| **API Gateway HMAC-signed downloads (`AllowAnonymous` + `FixedTimeEquals`)** | Passing JWT in query string or buffering downloads into JS `Blob` via `HttpClient` | Keeps JWTs out of server/proxy access logs and lets the browser stream multi-megabyte downloads natively to disk. *Caveat*: `Exports:SigningSecret` must be shared identically across `ApiGateway` and all exporting services (`ContactManagementApi`, `SegmentationService`, `AnalyticsService`). |
| **`OpenXmlWriter` + temp file for `.xlsx` vs. `CsvExportWriter` direct blob stream** | In-memory `MemoryStream` / `ClosedXML` DOM | `OpenXmlWriter` keeps memory flat (`O(chunk)`) even for 100k+ rows while avoiding `MemoryStream` LOH pressure; CSV needs no ZIP directory so it streams straight to `ExportBlobStorage.OpenWriteAsync` without touching local disk. |
| **Elasticsearch PIT + `search_after`** | Cosmos DB cross-partition query or ES `from`/`size` | PIT + `search_after` scales linearly past 10,000 rows with snapshot isolation and offloads export scans from operational Cosmos RU/s. |

---

## 4. Key Code References

| Component | File |
| --- | --- |
| **Shared Export Core & DI** | [ExportJobCoordinator.cs](../../src/Shared/InboxHero.Shared/Exports/ExportJobCoordinator.cs), [ExportBlobStorage.cs](../../src/Shared/InboxHero.Shared/Exports/ExportBlobStorage.cs), [ExportDownloadSigner.cs](../../src/Shared/InboxHero.Shared/Exports/ExportDownloadSigner.cs), [ExportEndpointHelpers.cs](../../src/Shared/InboxHero.Shared/Exports/ExportEndpointHelpers.cs), [ExportServiceCollectionExtensions.cs](../../src/Shared/InboxHero.Shared/Exports/ExportServiceCollectionExtensions.cs) |
| **Streaming CSV & Cleanup** | [CsvExportWriter.cs](../../src/Shared/InboxHero.Shared/Exports/CsvExportWriter.cs), [CountingWriteStream.cs](../../src/Shared/InboxHero.Shared/Exports/CountingWriteStream.cs), [ExpiredExportCleanupWorker.cs](../../src/Shared/InboxHero.Shared/Exports/ExpiredExportCleanupWorker.cs) |
| **ApiGateway Unified Download** | [ExportDownloadEndpointExtensions.cs](../../src/Services/InboxHero.ApiGateway/Extensions/ExportDownloadEndpointExtensions.cs) |
| **Contacts CSV Export** | [StartContactsExportEndpoint.cs](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Export/Start/StartContactsExportEndpoint.cs), [StreamContactsExportEndpoint.cs](../../src/Services/InboxHero.ContactManagementApi/Features/Contacts/Export/Stream/StreamContactsExportEndpoint.cs), [ContactsCsvExportWorker.cs](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Export/ContactsCsvExportWorker.cs), [ElasticsearchContactsExportReader.cs](../../src/Services/InboxHero.ContactManagementApi/Infrastructure/Export/ElasticsearchContactsExportReader.cs) |
| **Segment CSV Export** | [StartSegmentExportEndpoint.cs](../../src/Services/InboxHero.SegmentationService/Features/Segments/Export/Start/StartSegmentExportEndpoint.cs), [StreamSegmentExportEndpoint.cs](../../src/Services/InboxHero.SegmentationService/Features/Segments/Export/Stream/StreamSegmentExportEndpoint.cs), [SegmentCsvExportWorker.cs](../../src/Services/InboxHero.SegmentationService/Infrastructure/Exports/SegmentCsvExportWorker.cs) |
| **Campaign Excel Export** | [StartCampaignExcelExportEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Exports/StartCampaignExcel/StartCampaignExcelExportEndpoint.cs), [StreamCampaignExportEndpoint.cs](../../src/Services/InboxHero.AnalyticsService/Features/Exports/StreamExport/StreamCampaignExportEndpoint.cs), [CampaignExcelExportWorker.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/Exports/CampaignExcelExportWorker.cs), [CampaignExcelWorkbookBuilder.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/Exports/CampaignExcelWorkbookBuilder.cs), [ExcelXmlSanitizer.cs](../../src/Services/InboxHero.AnalyticsService/Infrastructure/Exports/ExcelXmlSanitizer.cs) |
| **Angular 22 Export Runner** | [export-runner.service.ts](../../src/Web/InboxHero.Web/src/app/shared/exports/export-runner.service.ts) |
