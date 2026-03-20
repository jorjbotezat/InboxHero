# Unlayer Integration — Agent Implementation Prompts

> Each section below is a self-contained prompt for a specific agent. Copy the full prompt and pass it to the agent. Prompts are ordered by dependency — execute in sequence unless marked as parallelizable.
>
> **Branching:** Every agent must create its own feature branch off `master` from `github.com/jorjbotezat/InboxHero`.

---

## Prompt 1: Backend Engineering Agent — Images Feature + Field Rename

**Agent:** `backend-engineering-agent`
**Branch:** `feature/unlayer-backend`
**Depends on:** Nothing (can run first, in parallel with Prompt 2)
**Estimated scope:** 3 new feature slices + field rename throughout domain + storage

### Prompt

```
You are implementing the backend part of the Unlayer visual email editor integration for InboxHero.
Repository: https://github.com/jorjbotezat/InboxHero

## Branch Setup

```bash
git fetch origin
git checkout master
git pull origin master
git checkout -b feature/unlayer-backend
```

## Context

InboxHero's EmailTemplateService stores HTML and design JSON in Azure Blob Storage. The field names
currently use "BeeFree" naming which needs to be renamed to vendor-neutral names. Additionally, three
new endpoints are needed for tenant image management (upload, list, delete).

There is NO server-side token endpoint needed for Unlayer — Unlayer uses a public projectId only.

## Task 1: Rename beeFreeJson → designJson throughout the backend

In the `EmailTemplate` domain entity:
- `BeeFreeJsonBlobPath` → `DesignJsonBlobPath`
- `EnableBeeFreeTemplate()` → `EnableVisualTemplate()`
- `MarkAsHtmlOnlyTemplate()` → keep or rename consistently
- `CreateFromBeeFree()` factory → `CreateVisual()`

In `AzureBlobTemplateStorage` (infrastructure):
- `SaveBeeFreeJsonAsync()` → `SaveDesignJsonAsync()`
- `GetBeeFreeJsonAsync()` → `GetDesignJsonAsync()`
- `DeleteBeeFreeJsonAsync()` → `DeleteDesignJsonAsync()`

In `ITemplateStorageService` interface — rename same methods.

In `UploadTemplateContentEndpoint.cs` / `UploadContentRequest`:
- `beeFreeJson?` → `designJson?`

In `GetTemplateContentEndpoint.cs` / `TemplateContentResponse`:
- `beeFreeJson?` → `designJson?`

In `TemplateResponse` (list/get response DTO):
- `beeFreeJsonBlobPath` → `designJsonBlobPath`
- `isBeeFreeTemplate` → `isVisualTemplate`

## Task 2: Extend ITemplateStorageService for image management

Add to `ITemplateStorageService`:

```csharp
Task<string> UploadImageAsync(Guid tenantId, Stream imageStream, string originalFileName, string contentType, CancellationToken ct);
Task<IReadOnlyList<TenantImageInfo>> ListImagesAsync(Guid tenantId, int page, int pageSize, CancellationToken ct);
Task DeleteImageAsync(Guid tenantId, Guid imageId, CancellationToken ct);
```

Where `TenantImageInfo` is a record:
```csharp
public sealed record TenantImageInfo(Guid Id, string Url, string FileName, long SizeBytes, DateTimeOffset UploadedAt);
```

Implement in `AzureBlobTemplateStorage`:
- Blob path for images: `{tenantId}/images/{Guid.NewGuid()}.{extension}`
- `UploadImageAsync` → upload blob with given content type, return full URL
- `ListImagesAsync` → list blobs under `{tenantId}/images/` prefix, paginate using Azure SDK, return `TenantImageInfo` list
- `DeleteImageAsync` → delete blob `{tenantId}/images/{imageId}.*` (match by GUID prefix)

## Task 3: Three image management feature slices

All three slices live under `Features/Templates/Images/`.

### 3a. UploadImage

**UploadTemplateImageEndpoint.cs**
- Route: `POST /templates/images`
- Accepts `IFormFile file` from multipart/form-data
- Validation: file present, content type in {image/jpeg, image/png, image/gif, image/webp}, size ≤ 5MB
- Returns 200 `{ "id": "guid", "url": "..." }` or 400/413

**UploadTemplateImageCommand.cs**
- `record UploadTemplateImageCommand(Stream ImageStream, string OriginalFileName, string ContentType, long FileSize) : IRequest<UploadImageResult>`

**UploadTemplateImageHandler.cs**
- Injects: `ITemplateStorageService`, `ITenantContext`
- Calls `storageService.UploadImageAsync(tenantContext.TenantId, ...)`
- Returns `UploadImageResult(Guid Id, string Url)`

### 3b. ListImages

**ListTemplateImagesEndpoint.cs**
- Route: `GET /templates/images`
- Query params: `[AsParameters] PaginationRequest pagination`
- Returns `PaginatedResult<TenantImageResponse>`

**ListTemplateImagesQuery.cs / Handler**
- Injects: `ITemplateStorageService`, `ITenantContext`
- Calls `storageService.ListImagesAsync(tenantContext.TenantId, pagination.Page, pagination.PageSize, ct)`
- Maps to `TenantImageResponse { Id, Url, FileName, SizeBytes, UploadedAt }`

### 3c. DeleteImage

**DeleteTemplateImageEndpoint.cs**
- Route: `DELETE /templates/images/{imageId:guid}`
- Returns 204 on success, 404 if not found

**DeleteTemplateImageCommand.cs / Handler**
- Injects: `ITemplateStorageService`, `ITenantContext`
- Calls `storageService.DeleteImageAsync(tenantContext.TenantId, imageId, ct)`

## Patterns to Follow

- Use `IEndpoint` interface for endpoint registration
- Use `ISender` from MediatR to dispatch commands/queries
- Use `ITenantContext` for all tenant ID resolution (never from client input)
- Use `PaginationRequest` from `InboxHero.Shared.Kernel.Results` for list endpoints
- No domain events for image operations — they are infrastructure, not domain
- Register endpoints in `Program.cs` using `.MapEndpoints()`

## Validation

1. `dotnet build src/Services/InboxHero.EmailTemplateService/` — zero errors
2. Verify renamed fields compile
3. Push branch: `git push origin feature/unlayer-backend`
```

---

## Prompt 2: DevOps Agent — Angular Environment Config

**Agent:** `devops-agent`
**Branch:** `feature/unlayer-devops`
**Depends on:** Nothing (runs in parallel with Prompt 1)
**Estimated scope:** 1-2 files modified

### Prompt

```
You are configuring the Angular environment for the Unlayer visual editor integration in InboxHero.
Repository: https://github.com/jorjbotezat/InboxHero

## Branch Setup

```bash
git fetch origin
git checkout master
git pull origin master
git checkout -b feature/unlayer-devops
```

## Context

InboxHero is integrating Unlayer as a drag-and-drop email template editor on the FREE plan.
Unlayer does NOT require server-side secrets — it only needs a public `projectId` from the Unlayer
dashboard. Sign up at https://unlayer.com/apps to get a free projectId.

## What to Change

### 1. Angular Environment Files

In `src/Web/InboxHero.Web/src/environments/environment.ts`:
```typescript
export const environment = {
  production: false,
  // ... existing fields ...
  unlayerProjectId: 0   // Replace with your Unlayer project ID from https://unlayer.com/apps
};
```

Apply the same to any other environment files found (e.g. `environment.development.ts`, `environment.prod.ts`).

### 2. Remove Any BeeFree Config

If `BeeFree__ClientId`, `BeeFree__ClientSecret`, or any BeeFree-related parameters exist in:
- Aspire AppHost `Program.cs`
- `appsettings.json` / `appsettings.Development.json` of EmailTemplateService

Remove them. Unlayer needs no server-side credentials.

## Notes

- Do NOT add unlayerProjectId as an Aspire secret/parameter — it lives in frontend only
- The AppHost only needs to manage server-side service config; Angular environment handles client config
- projectId is a public integer, not a secret

## Validation

1. TypeScript files must be syntactically valid
2. `dotnet build src/AppHost/` must succeed
3. Push branch: `git push origin feature/unlayer-devops`
```

---

## Prompt 3: Frontend Engineering Agent — Unlayer Editor

**Agent:** `frontend-engineering-agent`
**Branch:** `feature/unlayer-frontend`
**Depends on:** `feature/unlayer-backend` and `feature/unlayer-devops` merged to master first
**Estimated scope:** 1 new component + 3-4 updated files + npm install

### Prompt

```
You are implementing the Angular frontend for the Unlayer visual email editor integration in InboxHero.
Repository: https://github.com/jorjbotezat/InboxHero

## Branch Setup

```bash
git fetch origin
git checkout master
git pull origin master
git checkout -b feature/unlayer-frontend
```

The backend branch (feature/unlayer-backend) must already be merged to master before you start.

## Context

InboxHero is integrating Unlayer (https://unlayer.com) as a drag-and-drop email template editor on the
free plan. The backend EmailTemplateService now has:
- `POST /templates/images` — upload an image, returns `{ id, url }`
- `GET /templates/images` — list tenant images (paginated)
- `DELETE /templates/images/{imageId}` — delete a tenant image
- Field renamed: `beeFreeJson` → `designJson`, `isBeeFreeTemplate` → `isVisualTemplate`

## Step 1: Install Package

```bash
cd src/Web/InboxHero.Web
npm install angular-email-editor
```

## Step 2: Update Models

In `src/app/features/templates/models/template.model.ts` (or wherever models are defined):

```typescript
export interface EmailTemplate {
  id: string;
  tenantId: string;
  name: string;
  subject: string;
  description?: string;
  status: 'Draft' | 'Published';
  isVisualTemplate: boolean;      // was isBeeFreeTemplate
  hasContent: boolean;
  designJsonBlobPath?: string;    // was beeFreeJsonBlobPath
  createdAt: string;
  updatedAt?: string;
}

export interface TemplateContent {
  html: string;
  designJson?: string;            // was beeFreeJson
}

export interface TenantImage {
  id: string;
  url: string;
  fileName: string;
  sizeBytes: number;
  uploadedAt: string;
}
```

## Step 3: Update TemplatesService

In `templates.service.ts`:

```typescript
updateTemplateContent(id: string, html: string, designJson?: string): Observable<void> {
  return this.http.put<void>(`${this.apiUrl}/templates/${id}/content`, { html, designJson });
}

uploadImage(file: File): Observable<{ id: string; url: string }> {
  const formData = new FormData();
  formData.append('file', file);
  return this.http.post<{ id: string; url: string }>(`${this.apiUrl}/templates/images`, formData);
}

listImages(page = 1, pageSize = 10): Observable<PaginatedResult<TenantImage>> {
  return this.http.get<PaginatedResult<TenantImage>>(`${this.apiUrl}/templates/images`, {
    params: { page, pageSize }
  });
}

deleteImage(imageId: string): Observable<void> {
  return this.http.delete<void>(`${this.apiUrl}/templates/images/${imageId}`);
}
```

## Step 4: Create UnlayerEditorComponent

Create `src/app/features/templates/editor/unlayer-editor.component.ts`:

```typescript
import { Component, OnInit, ViewChild, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { EmailEditorComponent, EmailEditorModule } from 'angular-email-editor';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatToolbarModule } from '@angular/material/toolbar';
import { TemplatesService } from '../templates.service';
import { NotificationService } from '../../../core/services/notification.service';
import { environment } from '../../../../environments/environment';

const BLANK_DESIGN = {
  counters: { u_column: 1, u_row: 1, u_content_text: 1 },
  body: { rows: [], values: { backgroundColor: '#f4f4f4', defaultFontName: 'Arial', defaultFontSize: '14px', _meta: { htmlClassNames: 'u_body' } } }
};

@Component({
  selector: 'app-unlayer-editor',
  standalone: true,
  imports: [EmailEditorModule, MatButtonModule, MatIconModule, MatProgressSpinnerModule, MatToolbarModule],
  templateUrl: './unlayer-editor.component.html',
  styleUrl: './unlayer-editor.component.scss'
})
export class UnlayerEditorComponent implements OnInit {
  @ViewChild(EmailEditorComponent) emailEditor!: EmailEditorComponent;

  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private templatesService = inject(TemplatesService);
  private notifications = inject(NotificationService);

  templateId = '';
  isLoading = signal(true);
  isSaving = signal(false);

  editorOptions = {
    projectId: environment.unlayerProjectId,
    features: { stockImages: { enabled: false } }
  };

  private existingDesign: object | null = null;

  ngOnInit(): void {
    this.templateId = this.route.snapshot.paramMap.get('id')!;
    this.templatesService.getTemplateContent(this.templateId).subscribe({
      next: (content) => {
        if (content.designJson) {
          try { this.existingDesign = JSON.parse(content.designJson); } catch { this.existingDesign = null; }
        }
        this.isLoading.set(false);
      },
      error: () => this.isLoading.set(false)
    });
  }

  editorLoaded(): void {
    this.emailEditor.editor.loadDesign(this.existingDesign ?? BLANK_DESIGN);
    this.emailEditor.editor.registerCallback('selectImage', (_: unknown, done: (r: { url: string }) => void) => {
      const input = document.createElement('input');
      input.type = 'file';
      input.accept = 'image/jpeg,image/png,image/gif,image/webp';
      input.onchange = () => {
        const file = input.files?.[0];
        if (!file) return;
        this.templatesService.uploadImage(file).subscribe({
          next: ({ url }) => done({ url }),
          error: () => this.notifications.error('Failed to upload image')
        });
      };
      input.click();
    });
  }

  save(): void {
    this.isSaving.set(true);
    this.emailEditor.editor.exportHtml((data: { design: object; html: string }) => {
      this.templatesService.updateTemplateContent(this.templateId, data.html, JSON.stringify(data.design)).subscribe({
        next: () => { this.isSaving.set(false); this.notifications.success('Template saved'); },
        error: () => { this.isSaving.set(false); this.notifications.error('Failed to save template'); }
      });
    });
  }

  back(): void { this.router.navigate(['/templates']); }
}
```

Create `unlayer-editor.component.html`:
```html
<mat-toolbar color="primary">
  <button mat-icon-button (click)="back()"><mat-icon>arrow_back</mat-icon></button>
  <span>Edit Template</span>
  <span style="flex:1"></span>
  <button mat-raised-button (click)="save()" [disabled]="isSaving()">
    @if (isSaving()) { <mat-spinner diameter="18"></mat-spinner> } @else { <mat-icon>save</mat-icon> }
    Save
  </button>
</mat-toolbar>

@if (isLoading()) {
  <div style="display:flex;align-items:center;justify-content:center;height:calc(100vh - 64px)">
    <mat-spinner></mat-spinner>
  </div>
} @else {
  <email-editor (loaded)="editorLoaded()" [options]="editorOptions" style="height:calc(100vh - 64px)"></email-editor>
}
```

Create `unlayer-editor.component.scss`:
```scss
:host { display: block; height: 100vh; }
```

## Step 5: Add Route

In the templates feature routes (or `app.routes.ts`):
```typescript
{ path: 'templates/:id/editor', component: UnlayerEditorComponent }
```

## Step 6: Update Template List

In `template-list.component.ts`:
```typescript
editContent(template: EmailTemplate): void {
  if (template.isVisualTemplate) {
    this.router.navigate(['/templates', template.id, 'editor']);
  } else {
    this.router.navigate(['/templates', template.id, 'content']);
  }
}
```

Show an "isVisualTemplate" chip/badge in the template list rows so users can distinguish editor types.

## Step 7: Update Create Dialog

In `template-form-dialog.component.ts`:

Add `isVisualTemplate = signal(true)` and include in the create request.

In the form HTML, add before the submit button:
```html
<mat-form-field>
  <mat-label>Editor Type</mat-label>
  <mat-select [(value)]="isVisualTemplate">
    <mat-option [value]="true">Visual Editor (Unlayer)</mat-option>
    <mat-option [value]="false">HTML Code Editor</mat-option>
  </mat-select>
</mat-form-field>
```

After creation, navigate to `/templates/{id}/editor` if `isVisualTemplate`, otherwise `/templates/{id}/content`.

## Validation

1. `npm run build` in `src/Web/InboxHero.Web/` — zero errors, zero NG8xxx warnings
2. Push branch: `git push origin feature/unlayer-frontend`
```

---

## Prompt 4: Security Agent — Review

**Agent:** `security-agent`
**Branch:** `feature/unlayer-security` (fixes only if needed, else no branch)
**Depends on:** Prompts 1–3 merged

### Prompt

```
Review the Unlayer visual editor integration in InboxHero for security issues.
Repository: https://github.com/jorjbotezat/InboxHero (branch: master, after feature/unlayer-backend merged)

## Branch Setup (only if you make fixes)

```bash
git fetch origin && git checkout master && git pull origin master
git checkout -b feature/unlayer-security
```

## What Was Implemented

1. `POST /templates/images` — multipart upload endpoint in EmailTemplateService
2. `GET /templates/images` — list tenant images
3. `DELETE /templates/images/{imageId}` — delete tenant image
4. `UnlayerEditorComponent` in Angular using `angular-email-editor`
5. Unlayer `projectId` in Angular `environment.ts` (public — by design, not a secret)

## Review Focus

1. **Image upload**: MIME type validated server-side (not just extension), 5MB enforced, tenant ID from `ITenantContext` only (not client input)
2. **Tenant isolation**: blob paths always `{tenantId}/images/{guid}` — verify tenant can't access another tenant's images in list/delete
3. **HTML sanitization**: `designJson`/`html` in upload content endpoint — check for injection risks
4. **Auth**: all three image endpoints require authentication
5. **CSP**: if InboxHero has CSP middleware, `script-src` must allow `*.unlayer.com`
6. **CORS**: image upload endpoint not exposed with overly permissive CORS

If fixes needed, push `feature/unlayer-security`. Otherwise note "no changes required".
```

---

## Prompt 5: Testing Agent — Image Management Tests

**Agent:** `testing-agent`
**Branch:** `feature/unlayer-tests`
**Depends on:** `feature/unlayer-backend` merged

### Prompt

```
Write tests for the Unlayer integration backend in InboxHero.
Repository: https://github.com/jorjbotezat/InboxHero

## Branch Setup

```bash
git fetch origin && git checkout master && git pull origin master
git checkout -b feature/unlayer-tests
```

## What Was Implemented (to test)

1. `POST /templates/images` — upload image to Blob Storage
2. `GET /templates/images` — list tenant images (paginated)
3. `DELETE /templates/images/{imageId}` — delete tenant image
4. Field rename: `beeFreeJson` → `designJson` in content endpoints

## Tests to Write

### 1. UploadTemplateImageHandlerTests (unit)

- Happy path: valid stream → `ITemplateStorageService.UploadImageAsync` called with correct `tenantId` (from `ITenantContext`)
- Tenant isolation: `UploadImageAsync` receives tenant ID from context, not from command input

### 2. ListTemplateImagesHandlerTests (unit)

- Happy path: lists images for the current tenant only
- Pagination: `page=2, pageSize=5` passed through correctly to storage

### 3. DeleteTemplateImageHandlerTests (unit)

- Happy path: `DeleteImageAsync` called with correct `tenantId` and `imageId`

### 4. Content endpoint integration test (existing file, extend)

- `PUT /templates/{id}/content` with `{ html, designJson }` → 204
- `GET /templates/{id}/content` → returns `designJson` field (not `beeFreeJson`)

Follow existing test patterns in `tests/Services/InboxHero.EmailTemplateService.Tests/`.

## Validation

`dotnet test tests/Services/InboxHero.EmailTemplateService.Tests/` — all pass.
Push: `git push origin feature/unlayer-tests`
```

---

## Prompt 6: Architecture Agent — Final Review

**Agent:** `architecture-agent`
**Depends on:** All branches merged

### Prompt

```
Review the completed Unlayer integration in InboxHero for architectural compliance.
Repository: https://github.com/jorjbotezat/InboxHero (master, after all feature branches merged)

## What Was Implemented

1. Field rename: `beeFreeJson` → `designJson` (entity, storage, DTOs)
2. `POST /templates/images` — multipart upload, tenant-scoped Blob Storage
3. `GET /templates/images` — paginated list of tenant images
4. `DELETE /templates/images/{imageId}` — tenant-scoped delete
5. `UnlayerEditorComponent` in Angular (no server-side auth required)
6. Route `/templates/:id/editor`, create dialog editor type selector

## Verify Against Architecture Rules

- [ ] Vertical Slice Architecture: image slices in `Features/Templates/Images/`
- [ ] CQRS: upload/delete are commands; list is a query
- [ ] Tenant isolation: all operations use `ITenantContext.TenantId`
- [ ] No new Kafka topics (image ops are infrastructure)
- [ ] No new services, no new databases
- [ ] No secrets introduced (Unlayer projectId is frontend-only)
- [ ] Aspire AppHost unchanged (no new registrations needed)
- [ ] API backward compatibility: existing `/templates/{id}/content` still works

Produce a compliance report: ✅/❌ per rule, violations, risks.
This is review-only — no code changes.
```


---

## Prompt 1: Backend Engineering Agent — Image Upload Endpoint

**Agent:** `backend-engineering-agent`
**Depends on:** Nothing (can run first, in parallel with Prompt 2)
**Estimated scope:** 1 new feature slice + extend storage interface

### Prompt

```
Create a new vertical slice in the EmailTemplateService for image uploads used by the Unlayer visual editor.

## Context

InboxHero's EmailTemplateService already stores HTML and design JSON in Azure Blob Storage.
This task adds an image upload endpoint so the Unlayer drag-and-drop editor can store user-uploaded images
in tenant-scoped Azure Blob Storage.

There is NO server-side token endpoint needed for Unlayer — that was a BeeFree requirement. Unlayer
only needs a public projectId configured in the Angular frontend.

## What to Create

### 1. Rename Existing Field (Domain + Infrastructure)

In `EmailTemplate` (domain entity), rename:
- `BeeFreeJsonBlobPath` → `DesignJsonBlobPath`

In `AzureBlobTemplateStorage` (infrastructure), rename:
- `SaveBeeFreeJsonAsync()` → `SaveDesignJsonAsync()`
- `GetBeeFreeJsonAsync()` → `GetDesignJsonAsync()`
- `DeleteBeeFreeJsonAsync()` → `DeleteDesignJsonAsync()`

In `UploadTemplateContentEndpoint` and `GetTemplateContentEndpoint`:
- `beeFreeJson` → `designJson` in request/response DTOs

### 2. Extend Storage Interface

Add to `ITemplateStorageService`:

```csharp
Task<string> UploadImageAsync(Guid tenantId, Stream imageStream, string originalFileName, string contentType, CancellationToken ct);
```

Implement in `AzureBlobTemplateStorage`:
- Blob path: `{tenantId}/images/{Guid.NewGuid()}.{extension}`
- Store with the given Content-Type header
- Return the full blob URL

### 3. Feature Slice: `Features/Templates/UploadImage/`

Create these files:

**UploadTemplateImageEndpoint.cs**
- Route: `POST /templates/images`
- Accepts multipart/form-data with a single `file` field (`IFormFile`)
- Validates: file is present, content type is image/jpeg|png|gif|webp, size <= 5MB
- Dispatches `UploadTemplateImageCommand` via ISender
- Returns 200 `{ "url": "..." }` or 400/413 as appropriate

**UploadTemplateImageCommand.cs**
- Record implementing IRequest<UploadImageResult>
- Properties: `Stream ImageStream`, `string OriginalFileName`, `string ContentType`, `long FileSize`
- (TenantId is added by handler from ITenantContext)

**UploadTemplateImageHandler.cs**
- Implements IRequestHandler<UploadTemplateImageCommand, UploadImageResult>
- Injects: ITemplateStorageService, ITenantContext
- Delegates to `storageService.UploadImageAsync(tenantContext.TenantId, ...)`
- Returns `UploadImageResult { Url: string }`

**UploadImageResult.cs**
- Simple record: `public record UploadImageResult(string Url);`

### 4. Image Upload Response DTO

Create `ImageUploadResponse.cs`:
```csharp
public record ImageUploadResponse(string Url);
```

### 5. Validation Constants

File size limit: 5 * 1024 * 1024 (5MB)
Allowed content types: `image/jpeg`, `image/png`, `image/gif`, `image/webp`

## Patterns to Follow

- Use `IEndpoint` interface for endpoint registration (see existing endpoints like `ListTemplatesEndpoint.cs`)
- Use `ISender` from MediatR to dispatch commands
- Use `ITenantContext` to get the current tenant ID
- Use `ProblemDetails` for error responses (consistent with existing handlers)
- No domain events for image upload — it's a supporting operation, not a business event
- Register endpoint in `Program.cs` using `.MapEndpoints()`

## Validation

After implementation:
1. Run `dotnet build src/Services/InboxHero.EmailTemplateService/`
2. Ensure no build errors
3. Verify renamed fields compile (BeeFreeJsonBlobPath → DesignJsonBlobPath)
```

---

## Prompt 2: DevOps Agent — Aspire Configuration

**Agent:** `devops-agent`
**Depends on:** Nothing (can run in parallel with Prompt 1)
**Estimated scope:** 2 files modified

### Prompt

```
Update the Aspire AppHost and Angular environment configuration to add the Unlayer project ID for the visual email editor.

## Context

InboxHero is migrating from BeeFree.io to Unlayer for its visual email template editor.
Unlayer does NOT require any server-side secrets — unlike BeeFree, it only needs a public `projectId`
that is safe to include in frontend environment files.

Remove any BeeFree-related configuration (ClientId, ClientSecret) if it was added,
and add Unlayer project ID.

## What to Change

### 1. Angular Environment Files

In `src/Web/InboxHero.Web/src/environments/environment.ts`:
- Add `unlayerProjectId: 0` (placeholder, developer fills in their own)

In `src/Web/InboxHero.Web/src/environments/environment.development.ts` (if it exists):
- Add `unlayerProjectId: 0` (or a dev project ID)

### 2. Angular API URL type (if needed)

The projectId is a number (integer) in Unlayer's API:
```typescript
export const environment = {
  production: false,
  apiUrl: 'http://localhost:PORT',
  unlayerProjectId: 0   // Replace with your Unlayer project ID from https://unlayer.com/apps
};
```

### 3. Aspire AppHost

No new secrets needed. Unlayer projectId is a non-sensitive value.

If `BeeFree__ClientId` or `BeeFree__ClientSecret` parameters exist in the AppHost, remove them.

## Notes

- Do NOT add Unlayer projectId as a secret/parameter in Aspire — it belongs in environment.ts
- The AppHost only needs to set environment variables for server-side services; Angular environment files handle client-side config
- Verify the Angular app builds after the change: `npm run build` in `src/Web/InboxHero.Web/`

## Validation

1. Ensure Angular environment files are syntactically valid TypeScript
2. Ensure Aspire AppHost builds: `dotnet build src/AppHost/`
```

---

## Prompt 3: Frontend Engineering Agent — Unlayer Editor Component

**Agent:** `frontend-engineering-agent`
**Depends on:** Prompt 1 (backend image upload endpoint must exist first), Prompt 2 (environment config must be updated)
**Estimated scope:** 1 new component + 3 updated files + npm install

### Prompt

```
Implement the Unlayer visual email editor in the Angular application for InboxHero's EmailTemplateService.

## Context

InboxHero is integrating [Unlayer](https://unlayer.com) as a drag-and-drop email template editor.
The backend EmailTemplateService stores design JSON (renamed from beeFreeJson to designJson) alongside
rendered HTML in Azure Blob Storage. A new image upload endpoint exists at `POST /templates/images`.

The Angular frontend needs:
1. The `angular-email-editor` npm package installed
2. An `UnlayerEditorComponent` that wraps the Unlayer SDK
3. Updates to `TemplatesService` for design JSON and image upload
4. Updates to the template creation dialog to select editor type
5. Updated routing so Visual templates navigate to the Unlayer editor

## Step 1: Install the Package

```bash
cd src/Web/InboxHero.Web
npm install angular-email-editor
```

## Step 2: Update Models

In `src/app/features/templates/models/template.model.ts` (or wherever `EmailTemplate` is defined):

```typescript
export interface EmailTemplate {
  id: string;
  tenantId: string;
  name: string;
  subject: string;
  description?: string;
  status: 'Draft' | 'Published';
  isVisualTemplate: boolean;        // renamed from isBeeFreeTemplate
  hasContent: boolean;
  designJsonBlobPath?: string;      // renamed from beeFreeJsonBlobPath
  createdAt: string;
  updatedAt?: string;
}

export interface TemplateContent {
  html: string;
  designJson?: string;              // renamed from beeFreeJson
}

export interface UploadTemplateContentRequest {
  html: string;
  designJson?: string;              // renamed from beeFreeJson
}
```

## Step 3: Update TemplatesService

In `templates.service.ts`:

1. Update `updateTemplateContent()` to send `designJson` (not `beeFreeJson`):
```typescript
updateTemplateContent(id: string, html: string, designJson?: string): Observable<void> {
  return this.http.put<void>(`${this.apiUrl}/templates/${id}/content`, { html, designJson });
}
```

2. Add `uploadImage()` method:
```typescript
uploadImage(file: File): Observable<{ url: string }> {
  const formData = new FormData();
  formData.append('file', file);
  return this.http.post<{ url: string }>(`${this.apiUrl}/templates/images`, formData);
}
```

3. Update `getTemplateContent()` to use `designJson` in the response interface.

## Step 4: Create UnlayerEditorComponent

Create `src/app/features/templates/editor/unlayer-editor.component.ts`:

```typescript
import { Component, OnInit, ViewChild, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { EmailEditorComponent, EmailEditorModule } from 'angular-email-editor';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TemplatesService } from '../templates.service';
import { NotificationService } from '../../../core/services/notification.service';
import { environment } from '../../../../environments/environment';

const BLANK_DESIGN = {
  counters: { u_column: 1, u_row: 1, u_content_text: 1 },
  body: {
    rows: [],
    values: {
      backgroundColor: '#f4f4f4',
      defaultFontName: 'Arial',
      defaultFontSize: '14px',
      _meta: { htmlClassNames: 'u_body' }
    }
  }
};

@Component({
  selector: 'app-unlayer-editor',
  standalone: true,
  imports: [EmailEditorModule, MatButtonModule, MatIconModule, MatProgressSpinnerModule],
  templateUrl: './unlayer-editor.component.html',
  styleUrl: './unlayer-editor.component.scss'
})
export class UnlayerEditorComponent implements OnInit {
  @ViewChild(EmailEditorComponent) emailEditor!: EmailEditorComponent;

  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private templatesService = inject(TemplatesService);
  private notifications = inject(NotificationService);

  templateId = '';
  isLoading = signal(true);
  isSaving = signal(false);

  editorOptions = {
    projectId: environment.unlayerProjectId,
    features: {
      stockImages: { enabled: false }
    }
  };

  private existingDesign: object | null = null;

  ngOnInit(): void {
    this.templateId = this.route.snapshot.paramMap.get('id')!;
    this.templatesService.getTemplateContent(this.templateId).subscribe({
      next: (content) => {
        if (content.designJson) {
          try {
            this.existingDesign = JSON.parse(content.designJson);
          } catch {
            this.existingDesign = null;
          }
        }
        this.isLoading.set(false);
      },
      error: () => {
        this.isLoading.set(false);
      }
    });
  }

  editorLoaded(): void {
    const design = this.existingDesign ?? BLANK_DESIGN;
    this.emailEditor.editor.loadDesign(design);

    this.emailEditor.editor.registerCallback('selectImage', (_data: unknown, done: (result: { url: string }) => void) => {
      const input = document.createElement('input');
      input.type = 'file';
      input.accept = 'image/jpeg,image/png,image/gif,image/webp';
      input.onchange = () => {
        const file = input.files?.[0];
        if (!file) return;
        this.templatesService.uploadImage(file).subscribe({
          next: ({ url }) => done({ url }),
          error: () => this.notifications.error('Failed to upload image')
        });
      };
      input.click();
    });
  }

  save(): void {
    this.isSaving.set(true);
    this.emailEditor.editor.exportHtml((data: { design: object; html: string }) => {
      const { design, html } = data;
      this.templatesService
        .updateTemplateContent(this.templateId, html, JSON.stringify(design))
        .subscribe({
          next: () => {
            this.isSaving.set(false);
            this.notifications.success('Template saved');
          },
          error: () => {
            this.isSaving.set(false);
            this.notifications.error('Failed to save template');
          }
        });
    });
  }

  back(): void {
    this.router.navigate(['/templates']);
  }
}
```

Create `unlayer-editor.component.html`:
```html
<div class="editor-container">
  <div class="editor-toolbar">
    <button mat-icon-button (click)="back()" matTooltip="Back to templates">
      <mat-icon>arrow_back</mat-icon>
    </button>
    <span class="spacer"></span>
    <button mat-raised-button color="primary" (click)="save()" [disabled]="isSaving()">
      @if (isSaving()) {
        <mat-spinner diameter="18"></mat-spinner>
      } @else {
        <mat-icon>save</mat-icon>
      }
      Save
    </button>
  </div>

  @if (isLoading()) {
    <div class="loading">
      <mat-spinner></mat-spinner>
    </div>
  } @else {
    <email-editor
      (loaded)="editorLoaded()"
      [options]="editorOptions"
      style="height: calc(100vh - 64px);">
    </email-editor>
  }
</div>
```

Create `unlayer-editor.component.scss`:
```scss
.editor-container {
  display: flex;
  flex-direction: column;
  height: 100vh;
}

.editor-toolbar {
  display: flex;
  align-items: center;
  padding: 8px 16px;
  background: white;
  border-bottom: 1px solid #e0e0e0;
  gap: 8px;
}

.spacer { flex: 1; }

.loading {
  display: flex;
  align-items: center;
  justify-content: center;
  flex: 1;
}
```

## Step 5: Add Route

In `app.routes.ts` (or the templates feature routes file), add:
```typescript
{
  path: 'templates/:id/editor',
  component: UnlayerEditorComponent
}
```

## Step 6: Update Template List — Edit Content Button

In `template-list.component.ts` (or wherever templates are listed):

Add a helper:
```typescript
editContent(template: EmailTemplate): void {
  if (template.isVisualTemplate) {
    this.router.navigate(['/templates', template.id, 'editor']);
  } else {
    this.router.navigate(['/templates', template.id, 'content']);
  }
}
```

In the template list HTML, replace the hard-coded content navigation with `editContent(template)`.

Optionally show a badge/chip "Visual" vs "HTML" in the template list rows.

## Step 7: Update Template Creation Dialog

In `template-form-dialog.component.ts` (create template dialog):

Add a toggle for editor type:
```typescript
isVisualTemplate = signal(true); // default to visual editor
```

In the dialog HTML, add a toggle before or after the description field:
```html
<mat-form-field>
  <mat-label>Editor Type</mat-label>
  <mat-select [(value)]="isVisualTemplate">
    <mat-option [value]="true">Visual Editor (Unlayer)</mat-option>
    <mat-option [value]="false">HTML Code Editor</mat-option>
  </mat-select>
</mat-form-field>
```

Include `isVisualTemplate` in the create request:
```typescript
const request: CreateTemplateRequest = {
  name: form.name,
  subject: form.subject,
  description: form.description,
  isVisualTemplate: this.isVisualTemplate()
};
```

After successful creation, navigate to the appropriate editor based on `isVisualTemplate`.

## Validation

1. `npm run build` in `src/Web/InboxHero.Web/` — zero errors, zero NG warnings
2. Verify the editor route `/templates/:id/editor` loads without runtime errors
3. Verify the create template dialog shows the editor type selector
4. Verify the template list routes to the correct editor based on `isVisualTemplate`
```

---

## Prompt 4: Security Agent — Unlayer Integration Review

**Agent:** `security-agent`
**Depends on:** Prompts 1–3 complete
**Estimated scope:** Review only, possible small fixes

### Prompt

```
Review the Unlayer visual editor integration in InboxHero for security issues.

## Context

InboxHero has integrated [Unlayer](https://unlayer.com) as a drag-and-drop email template editor.
The integration includes:

1. **`POST /templates/images`** — multipart image upload endpoint in EmailTemplateService
2. **`UnlayerEditorComponent`** — Angular wrapper using `angular-email-editor` npm package
3. **Unlayer projectId** stored in Angular `environment.ts` (public, not a secret)
4. **Design JSON** saved alongside HTML in Azure Blob Storage

Key architectural note: Unlike BeeFree.io, Unlayer requires NO server-side secrets and NO token exchange
endpoint. The `projectId` is a public identifier — similar to a Google Analytics tracking ID.

## Security Areas to Review

### 1. Image Upload Endpoint

File: `src/Services/InboxHero.EmailTemplateService/Features/Templates/UploadImage/UploadTemplateImageEndpoint.cs`

Check:
- File type is validated server-side (not just by extension, but by content type header)
- File size is enforced (≤5MB)
- Tenant isolation: blob path must include `{tenantId}/` prefix from `ITenantContext`, NOT from client input
- The endpoint requires authentication (no anonymous access)
- Return value is a URL, not a path traversal vector

### 2. HTML Sanitization

File: `src/Services/InboxHero.EmailTemplateService/Features/Templates/UploadContent/UploadTemplateContentEndpoint.cs`

Verify that the `html` field in `UploadContentRequest` goes through validation (e.g., `ValidHtmlAttribute`)
before being stored. This is the rendered output from Unlayer — it could theoretically contain
injected scripts if a malicious user crafts a custom design.

### 3. Design JSON Validation

Check that `designJson` is validated as valid JSON before storage (not just stored blindly).
The `ValidJsonAttribute` (if it exists) should be applied to the `designJson` property.

### 4. Tenant Isolation — Image Paths

Verify the image blob path is constructed server-side from `ITenantContext.TenantId`.
The client must not be able to specify a `tenantId` in the upload request.

### 5. Content Security Policy

The Unlayer editor loads its SDK from `https://editor.unlayer.com` (CDN).
Check if InboxHero has a CSP middleware configured. If so, `script-src` must allow `*.unlayer.com`.

### 6. CORS

Verify the API Gateway does not expose the image upload endpoint with overly permissive CORS.
The `POST /templates/images` endpoint should only be callable from the InboxHero frontend origin.

## What to Fix

If you find issues, fix them directly in the code. Produce a brief summary of:
- What was found
- What was changed
- Any remaining risks with recommended mitigations

Do NOT change the authentication model — Unlayer's projectId being public is by design,
not a security flaw.
```

---

## Prompt 5: Testing Agent — Unlayer Integration Tests

**Agent:** `testing-agent`
**Depends on:** Prompts 1–3 complete
**Estimated scope:** 2–3 test classes

### Prompt

```
Write tests for the Unlayer visual editor integration in InboxHero.

## Context

InboxHero has integrated Unlayer as a visual email template editor. The backend (EmailTemplateService)
has a new `POST /templates/images` endpoint. No server-side token exchange is needed (Unlayer uses a
public projectId only).

## Tests to Write

### 1. Unit Test: `UploadTemplateImageHandlerTests`

File: `tests/Services/InboxHero.EmailTemplateService.Tests/Features/UploadImage/UploadTemplateImageHandlerTests.cs`

Test cases:
- **Happy path**: Valid JPEG stream → handler calls `ITemplateStorageService.UploadImageAsync` → returns URL
- **Tenant isolation**: UploadImageAsync is called with the tenantId from `ITenantContext`, not from command input

Use:
- NSubstitute or Moq for mocking
- `Guid.NewGuid()` for tenant and template IDs
- Arrange/Act/Assert pattern

### 2. Unit Test: `UploadTemplateImageEndpointValidationTests` (optional, if validator logic is complex)

Test the file size and content type validation:
- 5MB boundary (exactly 5MB should pass, 5MB+1 byte should fail)
- Allowed MIME types (image/jpeg, image/png, image/gif, image/webp pass; application/pdf fails)
- Missing file fails with 400

### 3. Integration Test: `TemplateContentEndpointTests`

File: `tests/Services/InboxHero.EmailTemplateService.Tests/Features/UploadContent/TemplateContentEndpointTests.cs` (or update existing)

Test:
- `PUT /templates/{id}/content` with `{ html, designJson }` returns 204
- `GET /templates/{id}/content` returns the stored `designJson` (after a PUT with designJson)
- `GET /templates/{id}/content` returns `null` designJson for an HTML-only template

Use the existing integration test fixtures and test WebApplicationFactory pattern from the service.

## Patterns to Follow

- Follow existing test patterns in `tests/Services/InboxHero.EmailTemplateService.Tests/`
- Use TestKit patterns if Akka actors are involved (they're not in this service)
- For integration tests, use `WebApplicationFactory<Program>` with test services substituted
- Keep test class names in format `{Feature}HandlerTests` for unit tests

## Validation

Run `dotnet test tests/Services/InboxHero.EmailTemplateService.Tests/` after writing tests.
All tests must pass.
```

---

## Prompt 6: Architecture Agent — Final Review

**Agent:** `architecture-agent`
**Depends on:** Prompts 1–5 complete
**Estimated scope:** Review only

### Prompt

```
Review the completed Unlayer visual email editor integration in InboxHero against architectural standards.

## What Was Implemented

1. **`POST /templates/images`** endpoint in EmailTemplateService
   - Multipart image upload
   - Azure Blob Storage: `{tenantId}/images/{guid}.{ext}`
   - Returns public blob URL

2. **Field rename**: `beeFreeJson` → `designJson` throughout backend and frontend

3. **`UnlayerEditorComponent`** in Angular
   - Uses `angular-email-editor` npm package
   - Route: `/templates/:id/editor`
   - Loads design JSON, saves design + HTML on export
   - Custom image upload via `registerCallback('selectImage', ...)`

4. **Template creation dialog** updated with editor type selector (Visual / HTML)

5. **No server-side token endpoint** (Unlayer does not require it)

## Architecture Standards to Verify

- [ ] Vertical Slice Architecture: image upload lives in `Features/Templates/UploadImage/`
- [ ] CQRS: endpoint → command → handler → storage (no query-side changes for upload)
- [ ] Outbox: no new domain events needed (image upload is infrastructure, not domain)
- [ ] Service boundary: all changes within EmailTemplateService
- [ ] Aspire: no secrets added (projectId is frontend-only)
- [ ] Angular: standalone components, signals, no NgModules added unnecessarily
- [ ] No new services, no new databases, no new Kafka topics
- [ ] API contract backward compatibility: existing `/templates/{id}/content` still works for HTML-only templates

## Review Outputs

Produce a compliance report stating:
- ✅ / ❌ for each architecture standard above
- Any violations found with recommended fixes
- Any non-obvious risks or technical debt introduced

This is a review-only task. Do NOT make code changes.
```
