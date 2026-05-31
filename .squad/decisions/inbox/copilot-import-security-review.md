# Security Review: Smart Import Engine
**Branch:** `feature/smart-import-engine`  
**Reviewed by:** Security Agent  
**Date:** 2026-05-31  
**Status:** ✅ All findings remediated

---

## Scope

Four API endpoints and their supporting infrastructure were audited:

| File | Purpose |
|---|---|
| `UploadImportFileEndpoint.cs` | Receives CSV file, stores in blob, returns headers |
| `StartImportEndpoint.cs` | Kicks off background processing for an uploaded job |
| `GetImportStatusEndpoint.cs` | Polls job status |
| `GetImportErrorsEndpoint.cs` | Streams the error-row CSV back to the caller |
| `ImportBlobStorage.cs` | Azure Blob Storage façade for import files |
| `ImportProcessingService.cs` | Background service; reads rows, upserts contacts |

---

## Findings & Remediations

### 🔴 FINDING 1 — No file-type validation on upload (HIGH)
**File:** `UploadImportFileEndpoint.cs`

**Risk:** An attacker with a `ContactManager` role could upload any file type (HTML, executable, script) using a `multipart/form-data` request with a spoofed `Content-Type`. The file is persisted to blob storage, its content is streamed back to parse headers, and no validation was performed.

**Attack scenarios:**
- Upload a crafted HTML/JS file → stored blob could be served as-is if a pre-signed URL is ever exposed.
- Upload a multi-megabyte binary → `ReadCsvHeaders` opens a `StreamReader` on the raw bytes with no bounds check.

**Remediation applied:**
```csharp
// Allowed MIME types whitelist
private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
{
    "text/csv", "application/csv", "application/vnd.ms-excel", "text/plain"
};

// Extension check
var extension = Path.GetExtension(file.FileName);
if (!string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
    return TypedResults.ValidationProblem(...);

// MIME check
if (!AllowedContentTypes.Contains(file.ContentType))
    return TypedResults.ValidationProblem(...);
```

Both guards return `ValidationProblem` (HTTP 400) before any blob interaction occurs.

---

### 🔴 FINDING 2 — No file size limit (HIGH)
**File:** `UploadImportFileEndpoint.cs`

**Risk:** No upper bound on `file.Length`. An attacker could upload a multi-GB file to:
- Exhaust Azure Blob Storage quota.
- Force the server to stream a huge blob back to `ReadCsvHeaders`, putting memory pressure on the process.
- Cause slow DoS on the background processing channel.

**Remediation applied:**
```csharp
private const long MaxFileSizeBytes = 50L * 1024 * 1024; // 50 MB

if (file.Length == 0)
    return TypedResults.ValidationProblem(...);

if (file.Length > MaxFileSizeBytes)
    return TypedResults.ValidationProblem(...);
```

The 50 MB limit is enforced *before* the stream is handed to blob storage. The check on empty files also guards against zero-byte uploads that would silently create orphaned blob/job entries.

> **Note:** Kestrel's default `MaxRequestBodySize` is ~28.6 MB. For environments where the form-data body limit is overridden, the application-level 50 MB limit acts as a second line of defence. Teams should ensure the Kestrel/reverse-proxy body limit matches or is lower than this constant.

---

### 🟡 FINDING 3 — Blob path traversal via unsanitized filename (MEDIUM)
**File:** `ImportBlobStorage.UploadFileAsync`

**Risk:** The blob path was constructed as:
```csharp
var blobPath = $"{tenantId}/{Guid.CreateVersion7()}/{fileName}";
```
A caller-controlled `fileName` such as `../../{otherTenantId}/uuid/file.csv` would produce a path that crosses the tenant prefix. Although the Azure SDK percent-encodes path segments before sending them to the REST API, the *stored string* in Cosmos DB would contain the raw traversal characters, and subsequent `DownloadFileAsync(blobPath)` calls would resolve to the crafted location.

**Remediation applied — `SanitizeFileName` in `ImportBlobStorage`:**
```csharp
private static string SanitizeFileName(string fileName)
{
    // Eliminates directory components (e.g. "../../other/foo.csv" → "foo.csv")
    var baseName = Path.GetFileName(fileName);

    // Replace anything that isn't word-chars, dash, or dot
    var sanitized = Regex.Replace(baseName, @"[^\w\-.]", "_");

    // Collapse ".." tricks ("foo..csv" → "foo.csv")
    sanitized = Regex.Replace(sanitized, @"\.{2,}", ".");

    return string.IsNullOrWhiteSpace(sanitized) ? "upload.csv" : sanitized;
}
```

The sanitized name is used in `UploadFileAsync`. `UploadErrorReportAsync` is already safe because its path is fully server-controlled (`{tenantId}/errors/{jobId}.csv`).

---

### 🟡 FINDING 4 — Cross-partition Cosmos DB query in background service (MEDIUM)
**File:** `ImportProcessingService.ProcessJobAsync`

**Risk / Impact:**
```csharp
// BEFORE (fan-out — no partition key)
var job = await db.ImportJobs.FirstOrDefaultAsync(j => j.Id == jobId, stoppingToken);
```
The `ImportJobs` container is partitioned by `TenantId`. Querying without the partition key triggers a cross-partition fan-out, which:
- Consumes RUs proportional to partition count (cost escalates with tenant count).
- Violates Cosmos DB best practices and could hit throughput limits under load.
- Implies the background service has no structural enforcement of tenant isolation at the data layer.

**Remediation applied:**
The `IImportJobQueue.Enqueue` signature was changed to carry both `JobId` and `TenantId`:
```csharp
// New queue item type
public sealed record ImportJobQueueItem(Guid JobId, Guid TenantId);

// Interface
void Enqueue(Guid jobId, Guid tenantId);

// Background service query — now partition-key scoped
var job = await db.ImportJobs
    .FirstOrDefaultAsync(j => j.Id == jobId && j.TenantId == tenantId, stoppingToken);
```

`StartImportEndpoint` now enqueues `(job.Id, job.TenantId)`, and `Program.cs` registers `Channel<ImportJobQueueItem>` instead of `Channel<Guid>`.

---

## Items Verified as Secure (No Changes Required)

### ✅ Tenant isolation — all 4 endpoints
Every endpoint that looks up a job filters by both `j.Id == jobId` **and** `j.TenantId == tenantId`. No cross-tenant data leakage is possible through the API layer.

```csharp
// Present in GetImportStatus, GetImportErrors, StartImport
.FirstOrDefaultAsync(j => j.Id == jobId && j.TenantId == tenantId, ct);
```

### ✅ Authorization — all 4 endpoints
All import endpoints are decorated with `.RequireAuthorization(InboxHeroPolicies.RequiresContactManager)`. No endpoint is reachable anonymously.

### ✅ Error report blob path not externally manipulable
`GetImportErrorsEndpoint` reads `job.ErrorLogBlobPath` from the DB record that was already validated as belonging to the caller's tenant. The path itself is always generated server-side by `WriteErrorReportAsync` using the template `{tenantId}/errors/{jobId}.csv` — it is never accepted from user input.

### ✅ No secrets in Kafka/Outbox payloads
Import jobs use an in-process `Channel<>` for coordination — no import-related data flows through Kafka or the Outbox, so there is no PII/secret leakage risk on that path.

### ✅ StartImportEndpoint — ColumnMappings tenant validation
`StartImportEndpoint` fetches the job using `j.TenantId == tenantId` before calling `job.StartProcessing(...)`. A tenant cannot submit column mappings for another tenant's job.

---

## Open / Follow-up Items (Not Yet Implemented)

| # | Risk | Recommendation |
|---|---|---|
| F5 | `ColumnMappings` values have no server-side allowlist | Validate that each mapped contact-property name is one of the known fields (`Email`, `FirstName`, `LastName`, `PhoneNumber`, `Company`, `JobTitle`) or an existing custom-schema field. Reject unknown mappings before processing. |
| F6 | No per-tenant import rate limit | A tenant can enqueue unlimited jobs. Add a rate/concurrency limit (e.g., max 3 in-flight jobs per tenant). |
| F7 | CSV content not sniffed | MIME type can be spoofed in the `Content-Type` header. Consider reading the first few bytes of the stream to confirm it looks like text (no null bytes). |
| F8 | `ImportJob.CreatedAt` uses `DateTime.UtcNow` (not `TimeProvider`) | Low priority. Makes unit-testing exact timestamps brittle, but not a direct security concern. |

---

## Files Changed

| File | Change |
|---|---|
| `Features/Contacts/Import/UploadImportFileEndpoint.cs` | Added size limit (50 MB), MIME type allowlist, extension check |
| `Infrastructure/BlobStorage/ImportBlobStorage.cs` | Added `SanitizeFileName` to strip path traversal from user-supplied filenames |
| `Infrastructure/Import/ImportProcessingService.cs` | Introduced `ImportJobQueueItem` record; changed channel type; query now uses partition key |
| `Features/Contacts/Import/StartImportEndpoint.cs` | `Enqueue(job.Id, job.TenantId)` — passes TenantId into queue item |
| `Program.cs` | Registers `Channel<ImportJobQueueItem>` instead of `Channel<Guid>` |
