# Implementation Plan: Smart Import Engine

## Objective
Create a robust tool for bulk-importing contacts from CSV/Excel files. The engine will allow users to map file columns to standard contact properties (`Email`, `FirstName`, `LastName`, `Phone`, etc.) and any tenant-defined `CustomFields` from their `ContactSchema`.

## Background & Motivation
Migrating data from other platforms is a common entry point for new users. A "Smart" import engine ensures that data is properly mapped and validated against the tenant's specific schema before it enters the system, preventing data corruption and ensuring consistency.

## Scope & Impact
- **Contact Management API:** New endpoints for file upload, mapping preview, and import execution.
- **Infrastructure:** Uses Azure Blob Storage for temporary file storage. Background processing is handled by an `ImportCoordinatorActor` (Akka.NET).
- **Domain:** New `ImportJob` entity to track the status, progress, and errors of an import session.
- **Frontend (Angular UI):** A wizard-style UI for uploading, mapping, and monitoring import progress.

## Proposed Solution
1. **Asynchronous Processing:** Imports are handled in the background. Users upload a file, receive a Job ID, and can navigate away while the import runs.
2. **Schema-Aware Mapping:** The UI dynamically fetches the `ContactSchema` to allow mapping file columns to custom properties.
3. **Smart Deduplication:** The engine uses the `Email` address as a unique identifier. Users can choose a "Duplicate Handling" strategy (Update vs Skip).
4. **Data Validation & Error Reporting:** The engine validates every row. Any row that fails validation or encounters an error is recorded in a detailed **Error Log**. Users can download a CSV of "Unimported Rows" with specific error messages at the end of the process.

## Implementation Steps

### 0. Branch Creation & Documentation
- Create a new git branch (e.g., `feature/smart-import-engine`).
- Save a copy of this implementation plan to the repository at `docs/add-smart-import-engine-plan.md` for offline reading.

### 1. Domain Layer Updates (Contact Management API)
- Create `ImportJob` aggregate:
  - Properties: `Id`, `TenantId`, `FileName`, `DuplicateStrategy` (Update|Skip), `Status` (Uploaded, Mapping, Processing, Completed, Failed), `TotalRows`, `ProcessedRows`, `SkippedRows`, `ErrorCount`, `ErrorLogBlobPath` (string), `CreatedAt`.
- Define `ImportMapping` value object: `ColumnName` -> `ContactProperty`.

### 2. Infrastructure Layer Updates
- Integrate `Azure Blob Storage` to store:
  - The original uploaded CSV.
  - The generated **Error Report CSV** (containing failed rows + an extra "Error" column).
- Implement a CSV parser (e.g., using `CsvHelper`).
- Add `DbSet<ImportJob>` to `ContactManagementDbContext`.

### 3. Application Layer & Execution Engine
- **Endpoints:**
  - `POST /api/contacts/import/upload`: Upload file and return metadata/headers.
  - `POST /api/contacts/import/start`: Submit column mappings, Duplicate Strategy, and start background job.
  - `GET /api/contacts/import/{jobId}`: Get current status and progress.
  - `GET /api/contacts/import/{jobId}/errors`: Download the Error Report CSV from Blob Storage.
- **Background Worker:**
  - Create `ImportCoordinatorActor` in `ContactManagementApi`.
  - The actor reads the file from Blob Storage in chunks.
  - For each row:
    - Validate email format and data types.
    - Query Cosmos DB for existing contact by `Email`.
    - Apply `DuplicateStrategy` (Update or Skip).
    - If a row fails: Increment `ErrorCount` and append the row data + error message to a temporary "Error" CSV file.
  - After processing all rows, upload the Error CSV to Blob Storage and update `ErrorLogBlobPath`.
  - Emit `ContactCreated` / `ContactUpdated` events for every row to trigger Automation Journeys.

### 4. Frontend / UI Updates (Angular)
- Create a new "Import Contacts" wizard:
  - **Step 1: Upload.** Drag and drop CSV file.
  - **Step 2: Map Fields.** A table where users match CSV headers to Contact properties.
  - **Step 3: Options.** Select duplicate handling strategy (Update vs Skip).
  - **Step 4: Progress/Results.** A real-time progress bar. If `ErrorCount > 0`, display a "Download Unimported Contacts" button.

### 5. Verification & Testing
- Unit tests: Verify deduplication and error logging logic.
- Integration tests: Verify the background actor correctly generates and stores the Error Report CSV in Blob Storage.
- E2E Tests: Upload a file with invalid data, wait for completion, and verify the downloaded Error Report contains the expected failures.
