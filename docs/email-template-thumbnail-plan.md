# Implementation Plan: Email Template Thumbnail Extraction & Visual Card Grid

## 1. Objective & Context

Extend `InboxHero.EmailTemplateService` and `InboxHero.Web` so that whenever an email template's HTML content is uploaded or updated (`PUT /api/templates/{templateId}/content`), a visual PNG snapshot of the full email template is rendered **asynchronously in the background** via the existing **SQL Server Transactional Outbox + Kafka (`template-events`)** pipeline, stored in **Azure Blob Storage** (`email-templates` container at `{tenantId}/{templateId}/thumbnail.png`), and displayed in a modern **Visual Card Grid** on the Angular Email Templates page (`TemplateListComponent`).

This specification is self-contained and directly executable by an AI coding agent or multi-agent team.

```
Working directory: C:\Users\BoteGeo\source\repos\InboxHero\InboxHero
Target branch: feat/email-template-thumbnails (branched from master)
```

---

## 2. Architectural Guardrails & Repository Conventions

1. **Vertical Slice Architecture & Minimal APIs**:
   - Place each endpoint in `Features/<Area>/<FeatureName>/` implementing `IEndpoint` (`src/Shared/InboxHero.Shared/Endpoints/IEndpoint.cs`).
   - `RegisterEndpointExtensions.MapEndpoints` automatically prefixes all `IEndpoint` routes with `/api`. Map routes inside `IEndpoint` without `/api` (e.g., `/images/{tenantId:guid}/templates/{templateId:guid}/thumbnail` becomes `/api/images/{tenantId}/templates/{templateId}/thumbnail`).
2. **System.Text.Json Source Generation**:
   - Register any new request/response DTOs or domain events in `EmailTemplateServiceJsonContext` (`src/Services/InboxHero.EmailTemplateService/Serialization/EmailTemplateServiceJsonContext.cs`).
3. **Domain-Driven Design (DDD) & Outbox Loop Prevention**:
   - `EmailTemplate.MarkContentUpdated()` sets `HasContent = true` and raises `EmailTemplateContentUpdatedDomainEvent`.
   - `EmailTemplate.SetThumbnail(string thumbnailBlobPath)` sets `ThumbnailBlobPath` and `LastModifiedAt = DateTime.UtcNow` **without** raising `EmailTemplateContentUpdatedDomainEvent`, preventing recursive Kafka event loops.
4. **Public Image Routing Through YARP (`images-route`)**:
   - `src/Services/InboxHero.ApiGateway/appsettings.json` already routes `/api/images/{**catch-all}` to `templates-cluster` with `AuthorizationPolicy: "Anonymous"` and `CorsPolicy: "default"`.
   - Serving template thumbnails at `GET /images/{tenantId:guid}/templates/{templateId:guid}/thumbnail` allows browser `<img [src]="...">` tags to load thumbnails directly without requiring JWT headers on image requests, while embedding a cache-busting query string (`?v={ticks}`) in `TemplateResponse.ThumbnailUrl`.

---

## 3. End-to-End Architecture Flow

```mermaid
sequenceDiagram
    participant UI as Angular Web (Editor / List)
    participant API as EmailTemplateService API
    participant SQL as SQL Server (EmailTemplates + Outbox)
    participant Blob as Azure Blob Storage
    participant Kafka as Kafka (template-events)
    participant Worker as KafkaEventsHandler + Playwright

    UI->>API: PUT /api/templates/{id}/content (HTML + DesignJson)
    API->>Blob: Save {tenantId}/{id}/template.html & template.json
    API->>SQL: MarkContentUpdated() + Outbox(EmailTemplateContentUpdatedDomainEvent)
    API-->>UI: 204 No Content (Fast Save)

    SQL->>Kafka: SqlOutboxProcessor publishes EmailTemplateContentUpdatedDomainEvent
    Kafka->>Worker: Dispatch to EmailTemplateContentUpdatedDomainEventHandler
    Worker->>Blob: Download {tenantId}/{id}/template.html (+ inline tenant images)
    Worker->>Worker: Render 600x800 PNG via Headless Chromium (Playwright)
    Worker->>Blob: Upload {tenantId}/{id}/thumbnail.png
    Worker->>SQL: template.SetThumbnail("{tenantId}/{id}/thumbnail.png")

    UI->>API: GET /api/templates (Paginated)
    API-->>UI: TemplateResponse[] with thumbnailUrl
    UI->>API: GET /api/images/{tenantId}/templates/{id}/thumbnail?v={ticks}
    API->>Blob: Stream {tenantId}/{id}/thumbnail.png
    API-->>UI: image/png
```

---

## 4. Detailed Implementation Specification by Stream

### Stream A: Domain Model, EF Core Persistence & DTOs (`InboxHero.EmailTemplateService`)

#### A1. Update `EmailTemplate.cs`
- **File**: `src/Services/InboxHero.EmailTemplateService/Domain/EmailTemplate.cs`
- **Changes**:
  - Add properties:
    ```csharp
    public bool HasContent { get; private set; }
    public string? ThumbnailBlobPath { get; private set; }
    ```
  - Update `MarkContentUpdated()`:
    ```csharp
    public void MarkContentUpdated()
    {
        HasContent = true;
        LastModifiedAt = DateTime.UtcNow;
        AddDomainEvent(new EmailTemplateContentUpdatedDomainEvent(this));
    }
    ```
  - Add `SetThumbnail(string thumbnailBlobPath)`:
    ```csharp
    public void SetThumbnail(string thumbnailBlobPath)
    {
        if (string.IsNullOrWhiteSpace(thumbnailBlobPath))
        {
            throw new ValidationException(nameof(ThumbnailBlobPath), "Thumbnail blob path cannot be empty");
        }

        ThumbnailBlobPath = thumbnailBlobPath.Trim();
        LastModifiedAt = DateTime.UtcNow;
    }
    ```
  - Add path builder:
    ```csharp
    public static string BuildThumbnailBlobPath(Guid tenantId, Guid templateId)
        => $"{tenantId}/{templateId}/thumbnail.png";
    ```

#### A2. Update `EmailTemplateDbContext.cs` & Add EF Core Migration
- **File**: `src/Services/InboxHero.EmailTemplateService/Infrastructure/DbContexts/EmailTemplateDbContext.cs`
- **Changes**:
  - In `OnModelCreating`, configure `HasContent` and `ThumbnailBlobPath`:
    ```csharp
    entity.Property(e => e.HasContent)
        .IsRequired()
        .HasDefaultValue(false);

    entity.Property(e => e.ThumbnailBlobPath)
        .HasMaxLength(500);
    ```
- **Migration**:
  - Add migration `AddTemplateThumbnailAndHasContent` under `src/Services/InboxHero.EmailTemplateService/Infrastructure/Migrations/` adding `HasContent` (`bit NOT NULL DEFAULT 0`) and `ThumbnailBlobPath` (`nvarchar(500) NULL`) to `EmailTemplates`.

#### A3. Update `TemplateResponse.cs`
- **File**: `src/Services/InboxHero.EmailTemplateService/Features/Templates/TemplateResponse.cs`
- **Changes**:
  - Add `string? ThumbnailUrl` and use `template.HasContent`:
    ```csharp
    namespace InboxHero.EmailTemplateService.Features.Templates;

    public sealed record TemplateResponse(
        Guid Id,
        string Name,
        string? Subject,
        string? Description,
        bool IsDraft,
        bool IsDeleted,
        bool IsVisualTemplate,
        bool HasContent,
        string? DesignJsonBlobPath,
        string? ThumbnailUrl,
        DateTime CreatedAt,
        DateTime? LastModifiedAt,
        DateTime? PublishedAt)
    {
        public TemplateResponse(EmailTemplate template) : this(
            template.Id,
            template.Name,
            template.Subject,
            template.Description,
            template.IsDraft,
            template.IsDeleted,
            template.DesignJsonBlobPath is not null,
            template.HasContent,
            template.DesignJsonBlobPath,
            template.ThumbnailBlobPath is not null
                ? $"/images/{template.TenantId}/templates/{template.Id}/thumbnail?v={(template.LastModifiedAt ?? template.CreatedAt).Ticks}"
                : null,
            template.CreatedAt,
            template.LastModifiedAt,
            template.PublishedAt)
        { }
    }
    ```

---

### Stream B: Blob Storage & Public Thumbnail Endpoint (`InboxHero.EmailTemplateService`)

#### B1. Update `ITemplateStorageService.cs` & `AzureBlobTemplateStorage.cs`
- **Files**:
  - `src/Services/InboxHero.EmailTemplateService/Domain/ITemplateStorageService.cs`
  - `src/Services/InboxHero.EmailTemplateService/Infrastructure/Storage/AzureBlobTemplateStorage.cs`
- **Changes**:
  - Add to `ITemplateStorageService`:
    ```csharp
    Task<string> SaveThumbnailAsync(Guid tenantId, Guid templateId, byte[] imageBytes, CancellationToken cancellationToken = default);
    Task<ImageStreamResult?> GetThumbnailStreamAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
    ```
  - Implement in `AzureBlobTemplateStorage`:
    - `private const string ThumbnailFileName = "thumbnail.png";`
    - `SaveThumbnailAsync` uploads `imageBytes` to `{tenantId}/{templateId}/thumbnail.png` with `ContentType = "image/png"`.
    - `GetThumbnailStreamAsync` checks `blobClient.ExistsAsync` and returns `new ImageStreamResult(download.Value.Content, "image/png", ThumbnailFileName)`.
    - Because `DeleteTemplateFilesAsync` deletes all blobs under prefix `{tenantId}/{templateId}/`, deleting a template automatically deletes `thumbnail.png`.

#### B2. Create `ServeTemplateThumbnailEndpoint.cs`
- **File**: `src/Services/InboxHero.EmailTemplateService/Features/Images/Serve/ServeTemplateThumbnailEndpoint.cs`
- **Implementation**:
  ```csharp
  namespace InboxHero.EmailTemplateService.Features.Images.Serve;

  public sealed class ServeTemplateThumbnailEndpoint : IEndpoint
  {
      public void MapEndpoint(IEndpointRouteBuilder app)
      {
          app.MapGet("/images/{tenantId:guid}/templates/{templateId:guid}/thumbnail",
              async (Guid tenantId, Guid templateId, ITemplateStorageService storage, HttpContext httpContext, CancellationToken ct) =>
                  await Handle(tenantId, templateId, storage, httpContext, ct))
          .AllowAnonymous()
          .RequireCors("PublicImages")
          .WithTags("Images")
          .WithName(nameof(ServeTemplateThumbnailEndpoint))
          .WithSummary("Serve a template thumbnail image (public)")
          .WithDescription("Streams a rendered email template preview thumbnail from blob storage.");
      }

      private static async Task<IResult> Handle(
          Guid tenantId,
          Guid templateId,
          ITemplateStorageService storage,
          HttpContext httpContext,
          CancellationToken ct)
      {
          var result = await storage.GetThumbnailStreamAsync(tenantId, templateId, ct);
          if (result is null)
          {
              return Results.NotFound();
          }

          httpContext.Response.Headers.CacheControl = "public, max-age=86400";
          return Results.Stream(result.Stream, result.ContentType, result.FileName);
      }
  }
  ```

---

### Stream C: Asynchronous HTML-to-Image Rendering via Kafka Outbox (`InboxHero.EmailTemplateService`)

#### C1. Add `Microsoft.Playwright` Package
- **Files**:
  - `Directory.Packages.props`: Add `<PackageVersion Include="Microsoft.Playwright" Version="1.52.0" />`
  - `src/Services/InboxHero.EmailTemplateService/InboxHero.EmailTemplateService.csproj`: Add `<PackageReference Include="Microsoft.Playwright" />`

#### C2. Create `ITemplateThumbnailGenerator.cs` & `PlaywrightTemplateThumbnailGenerator.cs`
- **Files**:
  - `src/Services/InboxHero.EmailTemplateService/Domain/ITemplateThumbnailGenerator.cs`
  - `src/Services/InboxHero.EmailTemplateService/Infrastructure/Thumbnails/PlaywrightTemplateThumbnailGenerator.cs`
- **Responsibilities**:
  - `Task<byte[]?> GenerateThumbnailAsync(Guid tenantId, string htmlContent, CancellationToken ct = default);`
  - **Self-Contained Tenant Image Inlining**:
    - Parse `<img ... src="..." ...>` attributes matching `/images/{tenantId:guid}/{imageId:guid}` (or `.../api/images/{tenantId:guid}/{imageId:guid}`).
    - Fetch the image stream from `IImageStorageService.GetImageStreamAsync(tenantId, imageId, ct)` and replace the `src` attribute with an inline `data:{contentType};base64,{base64Bytes}` URI so tenant-uploaded images render inside headless Chromium without requiring external network calls or dev HTTPS certificate trust.
  - **Chromium Snapshot**:
    - Ensure Chromium is installed on first invocation (`Microsoft.Playwright.Program.Main(["install", "chromium"])`).
    - Render HTML in a `600x800` viewport (`ViewportSize = new() { Width = 600, Height = 800 }`) and capture a PNG screenshot (`Type = ScreenshotType.Png`, `Clip = new() { X = 0, Y = 0, Width = 600, Height = 800 }`).

#### C3. Create `EmailTemplateContentUpdatedDomainEventHandler.cs`
- **File**: `src/Services/InboxHero.EmailTemplateService/EventHandlers/EmailTemplateContentUpdatedDomainEventHandler.cs`
- **Implementation**:
  - Implements `IRequestHandler<EmailTemplateContentUpdatedDomainEvent>`.
  - Fetches the `EmailTemplate` from `EmailTemplateDbContext` for `(notification.TenantId, notification.Id)`.
  - Loads HTML via `ITemplateStorageService.GetHtmlAsync(notification.TenantId, notification.Id, cancellationToken)`.
  - Calls `ITemplateThumbnailGenerator.GenerateThumbnailAsync(notification.TenantId, html, cancellationToken)`.
  - If bytes are returned, uploads to Blob Storage via `ITemplateStorageService.SaveThumbnailAsync(...)`, calls `template.SetThumbnail(blobPath)`, and saves to `EmailTemplateDbContext`.

#### C4. Register Event & Services in `Program.cs`
- **File**: `src/Services/InboxHero.EmailTemplateService/Program.cs`
- **Changes**:
  - Register `builder.Services.AddScoped<ITemplateThumbnailGenerator, PlaywrightTemplateThumbnailGenerator>();`
  - Update `OutboxEventTypeResolver` registration:
    ```csharp
    builder.Services.AddSingleton(_ =>
    {
        var resolver = new OutboxEventTypeResolver();
        resolver.Register<EmailTemplateContentUpdatedDomainEvent>();
        return resolver;
    });
    ```

---

### Stream D: Angular Visual Card Grid (`InboxHero.Web`)

#### D1. Update `template.model.ts`
- **File**: `src/Web/InboxHero.Web/src/app/features/templates/models/template.model.ts`
- **Changes**:
  - Add `thumbnailUrl?: string | null;` to `EmailTemplate`.

#### D2. Update `TemplateListComponent` (`ts`, `html`, `scss`)
- **Files**:
  - `src/Web/InboxHero.Web/src/app/features/templates/list/template-list.component.ts`
  - `src/Web/InboxHero.Web/src/app/features/templates/list/template-list.component.html`
  - `src/Web/InboxHero.Web/src/app/features/templates/list/template-list.component.scss`
- **Changes**:
  - Add helper `getThumbnailUrl(template: EmailTemplate): string | null` using `resolveTemplateImageUrl(template.thumbnailUrl)` and track broken image IDs in a signal `failedThumbnails = signal<Set<string>>(new Set())` with `onThumbnailError(templateId: string)` so any 404 falls back gracefully to the placeholder state.
  - Replace the `<table mat-table>` with a responsive **Visual Card Grid** (`grid-template-columns: repeat(auto-fill, minmax(280px, 1fr))`):
    - **Card Preview Area (`200px` height)**:
      - Displays `<img [src]="getThumbnailUrl(template)" [alt]="template.name" (error)="onThumbnailError(template.id)" loading="lazy" />` with `object-fit: cover; object-position: top center`.
      - When no thumbnail is available yet, displays a styled placeholder with a `mark_email_read` / `drafts` icon and status caption (`Preview generating…` when `template.hasContent` is true, or `No content yet` when false).
      - Top-left / top-right overlay badges: `Visual` / `HTML` badge and `Draft` / `Published` status badge.
      - Hover overlay button: **"Edit Content"** (`Open Visual Editor` / `Edit HTML`).
    - **Card Body**:
      - Template Name, Subject Line (`template.subject || 'No subject'`), optional description snippet, and Last Modified date.
    - **Card Footer Actions**:
      - Buttons for Edit Content (`brush` / `code`), Edit Metadata (`edit`), and Delete (`delete`).
  - Retain `<app-pagination>` at the bottom of the card grid.

---

## 5. Automated Testing & Verification Requirements

1. **Unit Tests (`tests/Services/InboxHero.EmailTemplateService.Tests`)**:
   - Create `tests/Services/InboxHero.EmailTemplateService.Tests/InboxHero.EmailTemplateService.Tests.csproj` and add it to `InboxHero.sln`.
   - **`EmailTemplateTests`**:
     - Verify `MarkContentUpdated()` sets `HasContent = true` and emits `EmailTemplateContentUpdatedDomainEvent`.
     - Verify `SetThumbnail()` sets `ThumbnailBlobPath` and updates `LastModifiedAt` without emitting `EmailTemplateContentUpdatedDomainEvent`.
     - Verify `TemplateResponse` formats `ThumbnailUrl` with cache-busting `?v={ticks}` when `ThumbnailBlobPath` is set and returns `null` when unset.
   - **`EmailTemplateContentUpdatedDomainEventHandlerTests`**:
     - Verify the handler retrieves HTML from `ITemplateStorageService`, invokes `ITemplateThumbnailGenerator`, saves the PNG via `SaveThumbnailAsync`, and updates `template.ThumbnailBlobPath`.
   - **`PlaywrightTemplateThumbnailGeneratorTests`**:
     - Verify `InlineTenantImagesAsync` rewrites `<img src="/images/{tenantId}/{imageId}">` and `<img src="https://localhost:5001/api/images/{tenantId}/{imageId}">` to `data:image/png;base64,...` using `IImageStorageService`.
2. **Verification Commands**:
   ```bash
   dotnet build InboxHero.sln --no-incremental
   dotnet test InboxHero.sln
   npm --prefix src/Web/InboxHero.Web run build
   ```
