# Unlayer Integration — Architecture Overview

> **Decision log:** Unlayer was chosen over BeeFree.io. See §2 for the full comparison.

## 1. Introduction

This document describes the architecture for integrating [Unlayer](https://unlayer.com) as InboxHero's drag-and-drop email template editor. Unlayer provides an official Angular wrapper (`angular-email-editor`) that embeds a full visual email builder, allowing users to create professional HTML email templates without writing code.

### Why Unlayer Over BeeFree.io

| Criterion | Unlayer | BeeFree.io |
|---|---|---|
| **Pricing (typical SaaS)** | $0–$250/mo | $350–$1,000+/mo |
| **Official Angular wrapper** | ✅ `angular-email-editor` npm package | ❌ JS-only SDK, manual init |
| **Server-side auth required** | ❌ None — just a `projectId` in config | ✅ Server-side token exchange every 5min |
| **Custom block API** | ✅ Powerful, developer-friendly | ⚠️ More limited |
| **Custom image upload** | ✅ Callback-based hooks | ✅ `filePicker.handler` |
| **White-labeling** | ✅ Full control | ✅ Full control |
| **Design JSON portability** | ✅ `exportHtml()` returns `{ design, html }` | ✅ `onSave(json, html)` |
| **Target user** | Developer-first SaaS | Enterprise / non-technical teams |

**Verdict for InboxHero:** Unlayer is the correct choice. InboxHero is a developer-built SaaS where the simpler auth model (no server-side token exchange), dramatically lower price, and official Angular component deliver higher value. The server-side BeeFree token exchange endpoint is entirely eliminated.

### Scope

- Angular `UnlayerEditorComponent` wrapping the `angular-email-editor` package
- Updated template creation and editing flows (Visual / HTML editor type selection)
- Image upload endpoint in EmailTemplateService (tenant-scoped Azure Blob Storage)
- Renamed storage field: `beeFreeJson` → `designJson`
- Configuration: Unlayer `projectId` (frontend-only, not a secret)

### Out of Scope

- Unlayer custom blocks / data sources
- Multi-user collaborative editing
- Template versioning / revision history
- CDN integration for production image delivery

---

## 2. System Context

```
┌─────────────────────────────────────────────────────────────────┐
│                        InboxHero Platform                        │
│                                                                   │
│  ┌──────────────┐     ┌─────────────────────┐     ┌───────────┐ │
│  │  Angular Web  │────▶│   API Gateway       │────▶│ EmailTpl  │ │
│  │  (Unlayer SDK)│     │   (YARP Proxy)      │     │ Service   │ │
│  └──────┬───────┘     └─────────────────────┘     └─────┬─────┘ │
│         │                                                │       │
│         │  SDK loaded from CDN (unlayer.com)             │       │
│         ▼                                                ▼       │
│  ┌──────────────┐                              ┌────────────────┐│
│  │ Unlayer CDN  │                              │ Azure Blob     ││
│  │ (SDK assets) │                              │ Storage        ││
│  └──────────────┘                              │ (HTML + JSON)  ││
│                                                └────────────────┘│
│                                                         │        │
│                              ┌───────────────────────────┘       │
│                              ▼                                    │
│                     ┌────────────────┐                            │
│                     │  SQL Server    │                            │
│                     │  (metadata)    │                            │
│                     └────────────────┘                            │
└─────────────────────────────────────────────────────────────────┘

No external auth API required — Unlayer uses projectId only.
```

---

## 3. Authentication Model

**Unlayer requires no server-side token exchange.** Authentication is handled entirely in the frontend via a public `projectId` obtained from the Unlayer dashboard.

```typescript
// In UnlayerEditorComponent
options = {
  projectId: environment.unlayerProjectId,
  user: {
    id: this.tenantContext.tenantId,      // tenant-scoped user isolation
    name: this.currentUser.name,
    email: this.currentUser.email
  }
};
```

| Property | Implementation |
|---|---|
| Secret required | ❌ None — `projectId` is a public identifier |
| Session isolation | `user.id` set to `tenantId` — isolates editor sessions per tenant |
| Token expiry | N/A — no tokens |
| Backend endpoint needed | ❌ Eliminated entirely |
| Configuration | `environment.unlayerProjectId` in Angular environments |

---

## 4. Data Flow — Save Template

When a user saves a template in the Unlayer editor:

```
┌──────────────┐      ┌───────────────┐      ┌────────────────┐      ┌──────────┐
│ Unlayer SDK  │      │ Angular       │      │ EmailTemplate  │      │ Azure    │
│ (in browser) │      │ Component     │      │ Service        │      │ Blob     │
└──────┬───────┘      └───────┬───────┘      └───────┬────────┘      └────┬─────┘
       │                      │                      │                     │
       │ exportHtml() → cb    │                      │                     │
       │ { design, html }     │                      │                     │
       │─────────────────────▶│                      │                     │
       │                      │                      │                     │
       │                      │ PUT /templates/{id}/ │                     │
       │                      │   content            │                     │
       │                      │ { html, designJson } │                     │
       │                      │─────────────────────▶│                     │
       │                      │                      │                     │
       │                      │                      │ SaveHtmlAsync()     │
       │                      │                      │────────────────────▶│
       │                      │                      │                     │
       │                      │                      │ SaveDesignJsonAsync()
       │                      │                      │────────────────────▶│
       │                      │                      │                     │
       │                      │                      │ Update DB metadata  │
       │                      │                      │ (MarkContentUpdated)│
       │                      │                      │                     │
       │                      │                      │ Outbox: Content     │
       │                      │                      │   UpdatedEvent      │
       │                      │                      │──▶ Kafka            │
       │                      │                      │   template-events   │
       │                      │◀─────────────────────│                     │
       │                      │ 204 No Content       │                     │
       ▼                      ▼                      ▼                     ▼
```

### Storage Layout (Azure Blob Storage)

```
email-templates/
  {tenantId}/
    {templateId}/
      template.html          ← Rendered HTML (always present)
      template.json          ← Unlayer design JSON (only for visual templates)
    images/
      {guid}.png             ← Uploaded images (shared across templates in tenant)
      {guid}.jpg
      {guid}.gif
      {guid}.webp
```

### Tenant Isolation

All blob paths are prefixed with `{tenantId}/`, ensuring complete tenant isolation:
- Templates: `{tenantId}/{templateId}/template.html`
- Images: `{tenantId}/images/{guid}.{ext}`
- Tenant ID extracted from `ITenantContext.TenantId` on every request
- Image URLs returned to the frontend are tenant-scoped blob paths

---

## 5. Image Upload Flow

When a user adds an image in the Unlayer editor:

```
┌──────────────┐      ┌───────────────┐      ┌────────────────┐      ┌──────────┐
│ Unlayer SDK  │      │ Angular       │      │ EmailTemplate  │      │ Azure    │
│ (in browser) │      │ uploadImage   │      │ Service        │      │ Blob     │
└──────┬───────┘      └───────┬───────┘      └───────┬────────┘      └────┬─────┘
       │                      │                      │                     │
       │ uploadImage callback │                      │                     │
       │ (file, done, fail)   │                      │                     │
       │─────────────────────▶│                      │                     │
       │                      │                      │                     │
       │                      │ POST /templates/     │                     │
       │                      │   images             │                     │
       │                      │ Content-Type:        │                     │
       │                      │   multipart/form-data│                     │
       │                      │─────────────────────▶│                     │
       │                      │                      │                     │
       │                      │                      │ Upload blob:        │
       │                      │                      │ {tenantId}/images/  │
       │                      │                      │   {guid}.{ext}      │
       │                      │                      │────────────────────▶│
       │                      │                      │                     │
       │                      │                      │◀────────────────────│
       │                      │                      │ Blob URL            │
       │                      │◀─────────────────────│                     │
       │                      │ { url: "https://..." }                     │
       │                      │                      │                     │
       │◀─────────────────────│                      │                     │
       │ done({ progress:100, │                      │                     │
       │   url })             │                      │                     │
       │                      │                      │                     │
       │ Image inserted in    │                      │                     │
       │ template editor      │                      │                     │
       ▼                      ▼                      ▼                     ▼
```

### Image Upload API Contract

```
POST /templates/images
Authorization: Bearer {user-token}
Content-Type: multipart/form-data

Form fields:
  file: <binary image data>

Response 200:
{
  "url": "https://{blob-host}/email-templates/{tenantId}/images/{guid}.png"
}

Response 400:
{
  "error": "Invalid file type. Allowed: JPEG, PNG, GIF, WebP"
}

Response 413:
{
  "error": "File too large. Maximum size: 5MB"
}
```

### Image Validation Rules

| Rule | Value |
|---|---|
| Allowed MIME types | `image/jpeg`, `image/png`, `image/gif`, `image/webp` |
| Max file size | 5 MB |
| File name | Generated GUID + original extension |
| Blob path | `{tenantId}/images/{guid}.{ext}` |
| Content-Type header on blob | Matches original MIME type |

---

## 6. Component Inventory

### 6.1 Backend Components (EmailTemplateService)

| Component | Type | Status | Description |
|---|---|---|---|
| `EmailTemplate` domain entity | Domain Model | 🔄 **Rename** | `BeeFreeJsonBlobPath` → `DesignJsonBlobPath` |
| `AzureBlobTemplateStorage` | Infrastructure | 🔄 **Rename** | `SaveBeeFreeJsonAsync()` → `SaveDesignJsonAsync()` |
| `UploadTemplateContentEndpoint` | Endpoint | 🔄 **Rename** | `beeFreeJson?` → `designJson?` in request/response |
| `GetTemplateContentEndpoint` | Endpoint | 🔄 **Rename** | `beeFreeJson?` → `designJson?` in response |
| **`UploadTemplateImageEndpoint`** | Endpoint | ❌ **NEW** | `POST /templates/images` — multipart upload |
| **`UploadTemplateImageHandler`** | Handler | ❌ **NEW** | Validates & stores image in Blob Storage |
| ~~`GetBeeFreeTokenEndpoint`~~ | ~~Endpoint~~ | ✅ **Not needed** | Unlayer requires no server-side token |
| ~~`BeeFreeSettings`~~ | ~~Configuration~~ | ✅ **Not needed** | No secrets required |

### 6.2 Frontend Components (Angular)

| Component | Type | Status | Description |
|---|---|---|---|
| `TemplateListComponent` | Component | 🔄 **Update** | Route to correct editor, show editor type badge |
| `TemplateFormDialogComponent` | Component | 🔄 **Update** | Add template type selector (HTML / Visual) |
| `TemplatesService` | Service | 🔄 **Update** | Add `uploadImage()`, update `updateTemplateContent()` |
| `EmailTemplate` interface | Model | 🔄 **Update** | Rename `beeFreeJsonBlobPath` → `designJsonBlobPath` |
| **`UnlayerEditorComponent`** | Component | ❌ **NEW** | Wraps `angular-email-editor`, full-screen editor |
| **`angular-email-editor`** | NPM Package | ❌ **NEW** | Official Unlayer Angular component |

### 6.3 Infrastructure

| Component | Status | Description |
|---|---|---|
| Aspire AppHost | 🔄 **Update** | Add `unlayerProjectId` env var to Angular (not a secret) |
| `environment.ts` | 🔄 **Update** | Add `unlayerProjectId: number` |
| API Gateway routes | ✅ No changes | `/templates/*` already proxied |
| Kafka topics | ✅ No changes | `template-events` already handles content updates |

---

## 7. Unlayer SDK Integration Details

### 7.1 Angular Integration

```typescript
import { EmailEditorComponent, EmailEditorModule } from 'angular-email-editor';

@Component({
  imports: [EmailEditorModule],
  template: `
    <email-editor
      (loaded)="editorLoaded()"
      [options]="editorOptions">
    </email-editor>
  `
})
export class UnlayerEditorComponent {
  @ViewChild(EmailEditorComponent) emailEditor!: EmailEditorComponent;

  editorOptions = {
    projectId: environment.unlayerProjectId,
    user: {
      id: this.tenantId,
      name: this.userName,
      email: this.userEmail
    },
    features: {
      stockImages: { enabled: false }   // use our own image upload only
    }
  };

  editorLoaded(): void {
    this.emailEditor.editor.loadDesign(this.existingDesign ?? BLANK_DESIGN);
    this.emailEditor.editor.addEventListener('design:updated', () => {
      this.hasUnsavedChanges = true;
    });
  }

  save(): void {
    this.emailEditor.editor.exportHtml((data) => {
      const { design, html } = data;
      this.templatesService
        .updateTemplateContent(this.templateId, html, JSON.stringify(design))
        .subscribe(() => this.notifications.success('Template saved'));
    });
  }
}
```

### 7.2 Custom Image Upload

Unlayer provides an `uploadImage` callback in the editor options for custom image hosting:

```typescript
editorOptions = {
  projectId: environment.unlayerProjectId,
  tools: {
    image: {
      properties: {
        src: { value: { url: '', width: 500, height: 100 } }
      }
    }
  }
};

// Register the custom upload handler after editor loads
editorLoaded(): void {
  this.emailEditor.editor.registerCallback('selectImage', (data, done) => {
    // Opens file input, uploads to our backend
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
```

### 7.3 Default Blank Design

```typescript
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
```

---

## 8. Configuration Model

### 8.1 Angular Environment

```typescript
// src/environments/environment.ts
export const environment = {
  production: false,
  unlayerProjectId: 12345        // your Unlayer project ID (not a secret)
};
```

### 8.2 Aspire AppHost

No secret parameters needed for Unlayer. The `projectId` is a public identifier that can safely live in `environment.ts`.

```csharp
// No BeeFree parameters needed in AppHost
// Only the image upload endpoint needs no new config (uses existing Blob Storage)
```

---

## 9. API Contract

### Image Upload Endpoint (New)

```
POST /templates/images
Authorization: Bearer {user-token}
Content-Type: multipart/form-data

Form fields:
  file: <binary image data>

Response 200:  { "url": "https://..." }
Response 400:  (invalid file type or missing file)
Response 413:  (file too large, >5MB)
```

### Updated Existing Endpoints

```
PUT /templates/{id}/content
{
  "html": "<html>...</html>",
  "designJson": "{...}"          ← renamed from beeFreeJson (optional, only for visual templates)
}

GET /templates/{id}/content
→ {
  "html": "<html>...</html>",
  "designJson": "{...}"          ← null for HTML-only templates
}
```

---

## 10. User Experience Flow

### Creating a New Template

```
1. User clicks "Add New Template"
2. Dialog shows editor type selector:
   ┌─────────────────────────────────────┐
   │  ● Visual Editor (Unlayer)          │ ← Default
   │  ○ HTML Code Editor                 │
   └─────────────────────────────────────┘
3. User fills name, subject, description
4. On submit:
   - API: POST /templates { isVisualTemplate: true/false }
   - Navigate to appropriate editor
```

### Editing a Visual Template

```
1. User clicks edit content on a Visual template
2. Angular loads template content (HTML + design JSON)
3. UnlayerEditorComponent initializes with design JSON
4. User edits visually using drag-and-drop
5. On save:
   - exportHtml() returns { design, html }
   - Angular sends PUT /templates/{id}/content { html, designJson }
   - Backend stores both in Azure Blob Storage
   - Domain event fires via Outbox pattern
```

### Editing an HTML Template

```
1. User clicks edit content on an HTML template
2. Existing HTML textarea editor loads (no change)
```

---

## 11. Error Handling

| Scenario | Handling |
|---|---|
| Unlayer CDN unreachable | Show "Editor unavailable" with fallback to HTML editor |
| Save fails | Show error notification; content remains in editor |
| Large design JSON (>5MB) | Azure Blob Storage handles up to 200GB; no practical limit |
| Invalid design JSON on load | Start with blank design, show warning |
| Image upload fails | Show error toast; image not inserted |

---

## 12. Security Considerations

1. **No Server-Side Secrets**: Unlike BeeFree, Unlayer requires no `client_secret`. The `projectId` is a public identifier — no secrets management needed
2. **Tenant Isolation via User ID**: `user.id` set to `tenantId` in editor options
3. **HTML Sanitization**: `ValidHtmlAttribute` validates rendered HTML from Unlayer before storage
4. **Input Validation**: `ValidJsonAttribute` validates design JSON before storage
5. **Image Upload Validation**: File type whitelist, max 5MB, server-side MIME type verification
6. **Tenant Isolation for Images**: All image blob paths prefixed with `{tenantId}/` — extracted server-side from `ITenantContext`
7. **CSP Headers**: May need `script-src` allowlist for `unlayer.com` CDN
8. **Image URL Exposure**: Image URLs use GUIDs — no sensitive data in paths

---

## 13. Architectural Compliance

| Rule | Compliance |
|---|---|
| Vertical Slice Architecture | ✅ New feature in `Features/Templates/UploadImage/` |
| CQRS | ✅ Image upload is a command (stores to blob, no domain events) |
| Outbox Pattern | ✅ No changes — existing content update events used |
| No HTTP between services | ✅ No inter-service calls introduced |
| Service boundary | ✅ All changes within EmailTemplateService |
| Aspire registration | ✅ No new secrets — Unlayer projectId is frontend-only |
| No new databases | ✅ Uses existing SQL Server + Blob Storage |
| No new Kafka topics | ✅ Uses existing `template-events` |
