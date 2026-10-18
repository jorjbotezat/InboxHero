# Implementation Plan: Email Template Catalog Microservice, Aspire Resource Seeding & Unlayer PlatformAdmin Workflow

## 1. Objective & Context

Introduce a dedicated microservice, **`InboxHero.TemplateCatalogService`**, that manages a platform-wide catalog of curated **Unlayer visual email templates** (`template.html` + `design.json`).

- **Persistence**:
  - **PostgreSQL (`inboxHero-TemplateCatalogDb`)**: Stores catalog template metadata (`CatalogTemplate` aggregate: `Id`, `Slug`, `Name`, `Category`, `Subject`, `Description`, `HtmlBlobPath`, `DesignJsonBlobPath`, `HasContent`, `IsActive`) on the existing `postgres` resource in `InboxHero.AppHost`.
  - **Azure Blob Storage (`inboxHero-template-storage`)**: Stores template HTML and Unlayer JSON documents in a dedicated `template-catalog` container (`catalog/{templateId}/template.html` and `catalog/{templateId}/template.json`).
- **Aspire Dashboard Seeding Flow**:
  - Starter Unlayer templates (`metadata.json`, `design.json`, `template.html`) live in the repository under `src/Services/InboxHero.TemplateCatalogService/SeedData/Templates/<slug>/`.
  - `InboxHero.AppHost` registers an interactive **"Populate Template Catalog"** command button on `inboxhero-templatecatalogservice` using `.WithHttpCommand(...)`. Clicking the button in the Aspire Dashboard triggers `POST /api/catalog/seed`, which uploads the seed HTML and Unlayer JSON files from the repository to Azure Blob Storage and upserts the metadata records into PostgreSQL.
- **Role-Based Access Control**:
  - **Write / Edit / Delete (`POST`, `PATCH`, `PUT`, `DELETE`)**: Restricted strictly to **`PlatformAdmin`** (`InboxHeroPolicies.RequiresPlatformAdmin`). Only `PlatformAdmin` can create catalog templates, edit their Unlayer design, or delete them.
  - **Read / Browse (`GET /api/catalog/templates`, `GET /api/catalog/templates/{id}`, `GET /api/catalog/templates/{id}/content`)**: Accessible to any authenticated user so tenant users can browse the catalog and clone a catalog template into their workspace (`InboxHero.EmailTemplateService`), and `PlatformAdmin` can manage the catalog.

```
Working directory: C:\Users\BoteGeo\source\repos\InboxHero\InboxHero
Target branch: feat/email-template-catalog (branched from master)
```

---

## 2. Architectural Guardrails & Repository Conventions

1. **Vertical Slice Architecture & Minimal APIs**:
   - Place each endpoint in `Features/<Area>/<FeatureName>/` implementing `IEndpoint` (`src/Shared/InboxHero.Shared/Endpoints/IEndpoint.cs`).
   - `RegisterEndpointExtensions.MapEndpoints` automatically prefixes all `IEndpoint` routes with `/api`. Map routes inside `IEndpoint` as `/catalog/...` (which exposes `/api/catalog/...`).
2. **Global Platform Resource (No `X-Tenant-Id` Requirement)**:
   - Because catalog templates are global platform resources rather than tenant-partitioned entities, `InboxHero.TemplateCatalogService/Program.cs` calls `app.UseAuthentication()` and `app.UseAuthorization()` **without** `app.UseTenantContext()`.
   - This allows `PlatformAdmin` users to create, seed, and edit catalog templates in Unlayer without needing an active tenant header (`X-Tenant-Id`), while authenticated tenant users can browse and clone catalog templates seamlessly.
3. **System.Text.Json Source Generation**:
   - Register all request/response DTOs and seed metadata models in `TemplateCatalogServiceJsonContext` (`src/Services/InboxHero.TemplateCatalogService/Serialization/TemplateCatalogServiceJsonContext.cs`).

---

## 3. End-to-End Architecture Flow

```mermaid
flowchart LR
    subgraph Repo["Git Repository"]
        SeedFiles["SeedData/Templates/<slug>/\n- metadata.json\n- design.json (Unlayer)\n- template.html"]
    end

    subgraph Aspire["Aspire Dashboard"]
        SeedBtn["Button: 'Populate Template Catalog'\n(.WithHttpCommand)"]
    end

    subgraph CatalogApi["InboxHero.TemplateCatalogService"]
        SeedEndpoint["POST /api/catalog/seed"]
        CatalogEndpoints["GET / POST / PATCH / PUT / DELETE\n/api/catalog/templates"]
        Postgres[("PostgreSQL\n(inboxHero-TemplateCatalogDb)")]
        Blob[("Azure Blob Storage\n(container: template-catalog)")]
    end

    subgraph Web["InboxHero.Web (Angular)"]
        AdminEditor["PlatformAdmin:\nUnlayer Catalog Editor"]
        TenantGallery["Tenant User:\nBrowse Catalog & 'Use Template'"]
    end

    SeedBtn -->|POST /api/catalog/seed| SeedEndpoint
    SeedFiles -->|Read from disk| SeedEndpoint
    SeedEndpoint -->|Upload HTML & JSON| Blob
    SeedEndpoint -->|Upsert metadata| Postgres
    AdminEditor -->|PUT /api/catalog/templates/{id}/content\n(RequiresPlatformAdmin)| CatalogEndpoints
    TenantGallery -->|GET /api/catalog/templates/{id}/content\nClone to EmailTemplateService| CatalogEndpoints
    CatalogEndpoints --> Postgres
    CatalogEndpoints --> Blob
```

---

## 4. Detailed Implementation Specification by Stream

### Stream A: Aspire Infrastructure, Resource Names & API Gateway Routing

#### A1. Update `ResourceNames.cs` (`InboxHero.Shared.Aspire`)
- **File**: `src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs`
- **Changes**:
  - Add database resource constant:
    ```csharp
    public const string TemplateCatalogDb = "inboxHero-TemplateCatalogDb";
    ```
  - Under `ResourceNames.Services`, add:
    ```csharp
    public const string TemplateCatalogService = "inboxhero-templatecatalogservice";
    ```

#### A2. Wire `InboxHero.TemplateCatalogService` & Seed Command in `InboxHero.AppHost`
- **Files**:
  - `src/Aspire/InboxHero.AppHost/InboxHero.AppHost.csproj`: Add project reference to `..\..\Services\InboxHero.TemplateCatalogService\InboxHero.TemplateCatalogService.csproj`.
  - `src/Aspire/InboxHero.AppHost/Program.cs`:
    ```csharp
    var templateCatalogService = builder.AddProject<Projects.InboxHero_TemplateCatalogService>(ResourceNames.Services.TemplateCatalogService);
    ...
    var templateCatalogDb = postgres.AddDatabase(ResourceNames.TemplateCatalogDb);
    ...
    templateCatalogService
        .WithReference(templateCatalogDb)
        .WaitFor(templateCatalogDb)
        .WithReference(blobs)
        .WaitFor(blobs)
        .WithKeycloakAuth(keycloak)
        .WithEndpoint("http", e => e.Port = 5116)
        .WithEndpoint("https", e => e.Port = 5117)
        .WithIconName("BookContacts", IconVariant.Filled)
        .WithHttpCommand(
            path: "/api/catalog/seed",
            displayName: "Populate Template Catalog",
            commandOptions: new HttpCommandOptions
            {
                Description = "Seeds curated Unlayer email templates (HTML + JSON) from the repository into Azure Blob Storage and PostgreSQL.",
                Method = HttpMethod.Post,
                IconName = "DatabaseArrowUp",
                IconVariant = IconVariant.Filled,
                ConfirmationMessage = "Populate the Email Template Catalog with starter Unlayer templates from the repository?"
            });
    ```
  - Add `.WithReference(templateCatalogService)` and `.WaitFor(templateCatalogService)` to `apiGateway`.

#### A3. Add YARP Routes in `InboxHero.ApiGateway`
- **File**: `src/Services/InboxHero.ApiGateway/appsettings.json`
- **Changes**:
  - Under `ReverseProxy.Routes`, add:
    ```json
    "catalog-route": {
      "ClusterId": "catalog-cluster",
      "Match": {
        "Path": "/api/catalog/{**catch-all}"
      },
      "AuthorizationPolicy": "Default"
    },
    "catalog-openapi": {
      "ClusterId": "catalog-cluster",
      "Match": {
        "Path": "/openapi/catalog/{**catch-all}"
      },
      "AuthorizationPolicy": "Default",
      "Transforms": [
        {
          "PathPattern": "/openapi/{**catch-all}"
        }
      ]
    }
    ```
  - Under `ReverseProxy.Clusters`, add:
    ```json
    "catalog-cluster": {
      "Destinations": {
        "destination1": {
          "Address": "https://inboxhero-templatecatalogservice"
        }
      }
    }
    ```

---

### Stream B: `InboxHero.TemplateCatalogService` Domain, PostgreSQL & Blob Storage

#### B1. Create `InboxHero.TemplateCatalogService.csproj` & Wire into `InboxHero.sln`
- **File**: `src/Services/InboxHero.TemplateCatalogService/InboxHero.TemplateCatalogService.csproj`
- **Implementation**:
  ```xml
  <Project Sdk="Microsoft.NET.Sdk.Web">

    <PropertyGroup>
      <DockerDefaultTargetOS>Linux</DockerDefaultTargetOS>
      <DockerfileContext>..\..\..</DockerfileContext>
    </PropertyGroup>

    <ItemGroup>
      <PackageReference Include="Aspire.Azure.Storage.Blobs" />
      <PackageReference Include="Microsoft.AspNetCore.OpenApi" />
      <PackageReference Include="Microsoft.EntityFrameworkCore" />
      <PackageReference Include="Microsoft.EntityFrameworkCore.Design">
        <PrivateAssets>all</PrivateAssets>
        <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
      </PackageReference>
      <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" />
    </ItemGroup>

    <ItemGroup>
      <ProjectReference Include="..\..\Aspire\InboxHero.ServiceDefaults\InboxHero.ServiceDefaults.csproj" />
      <ProjectReference Include="..\..\Shared\InboxHero.Shared.Contracts\InboxHero.Shared.Contracts.csproj" />
      <ProjectReference Include="..\..\Shared\InboxHero.Shared.Kernel\InboxHero.Shared.Kernel.csproj" />
      <ProjectReference Include="..\..\Shared\InboxHero.Shared\InboxHero.Shared.csproj" />
    </ItemGroup>

    <ItemGroup>
      <Content Include="SeedData\**" CopyToOutputDirectory="PreserveNewest" />
    </ItemGroup>

  </Project>
  ```

#### B2. Create `CatalogTemplate` Aggregate Root
- **File**: `src/Services/InboxHero.TemplateCatalogService/Domain/CatalogTemplate.cs`
- **Properties & Invariants**:
  - Inherits from `AuditableEntity, IAggregateRoot`.
  - Properties:
    - `public string Slug { get; private set; } = null!;` (lowercase alphanumeric + hyphens, max 100 chars)
    - `public string Name { get; private set; } = null!;` (max 200 chars)
    - `public string Category { get; private set; } = null!;` (max 100 chars, e.g., `"Onboarding"`, `"Product"`, `"Newsletter"`, `"Promotional"`, `"Events"`)
    - `public string? Subject { get; private set; }` (max 500 chars)
    - `public string? Description { get; private set; }` (max 1000 chars)
    - `public string HtmlBlobPath { get; private set; } = null!;` (`catalog/{Id}/template.html`)
    - `public string DesignJsonBlobPath { get; private set; } = null!;` (`catalog/{Id}/template.json`)
    - `public bool HasContent { get; private set; }`
    - `public bool IsActive { get; private set; } = true;`
  - Factory & Domain Methods:
    - `public static CatalogTemplate Create(string slug, string name, string category, string? subject = null, string? description = null, Guid? id = null)`
    - `public void UpdateMetadata(string name, string category, string? subject, string? description)`
    - `public void MarkContentUpdated()` (`HasContent = true; LastModifiedAt = DateTime.UtcNow;`)

#### B3. Create `TemplateCatalogDbContext` & Initial PostgreSQL Migration
- **File**: `src/Services/InboxHero.TemplateCatalogService/Infrastructure/DbContexts/TemplateCatalogDbContext.cs`
- **Configuration**:
  - Table `CatalogTemplates` with primary key `Id`.
  - Unique index on `Slug`.
  - Indexes on `Category` and `IsActive`.
  - Add initial EF Core migration under `Infrastructure/Migrations/`.

#### B4. Create `ICatalogStorageService` & `AzureBlobCatalogStorage`
- **Files**:
  - `src/Services/InboxHero.TemplateCatalogService/Domain/ICatalogStorageService.cs`
  - `src/Services/InboxHero.TemplateCatalogService/Infrastructure/Storage/AzureBlobCatalogStorage.cs`
- **Implementation**:
  - Uses container `"template-catalog"`.
  - Blob paths:
    - `catalog/{templateId}/template.html` (`text/html`)
    - `catalog/{templateId}/template.json` (`application/json`)
  - Methods: `SaveHtmlAsync`, `SaveDesignJsonAsync`, `GetHtmlAsync`, `GetDesignJsonAsync`, `DeleteTemplateFilesAsync`.

---

### Stream C: Curated Unlayer Seed Files, Aspire Seed Endpoint & Catalog CRUD Endpoints

#### C1. Repository Seed Files (`SeedData/Templates/<slug>/`)
- **Directory**: `src/Services/InboxHero.TemplateCatalogService/SeedData/Templates/`
- Each subfolder contains:
  - `metadata.json`:
    ```json
    {
      "id": "11111111-1111-1111-1111-111111111101",
      "slug": "welcome-onboarding",
      "name": "Welcome & Onboarding",
      "category": "Onboarding",
      "subject": "Welcome to InboxHero — Let's get started!",
      "description": "Clean onboarding template with a hero header, 3-step getting-started checklist, and primary call-to-action button."
    }
    ```
  - `design.json`: Valid Unlayer visual editor JSON (`counters`, `body.rows`, `columns`, `contents` with heading, text, button, divider, and footer blocks).
  - `template.html`: Complete, responsive HTML email matching `design.json` (passes `ValidHtmlAttribute` validation — no `<script>` tags or inline JS handlers).
- Provide 5 starter templates:
  1. `welcome-onboarding` (`Category: "Onboarding"`)
  2. `product-launch` (`Category: "Product"`)
  3. `monthly-newsletter` (`Category: "Newsletter"`)
  4. `seasonal-promotion` (`Category: "Promotional"`)
  5. `webinar-invitation` (`Category: "Events"`)

#### C2. Create `SeedCatalogEndpoint` & `SeedCatalogCommand`
- **Files**:
  - `src/Services/InboxHero.TemplateCatalogService/Features/Catalog/Seed/SeedCatalogEndpoint.cs`
  - `src/Services/InboxHero.TemplateCatalogService/Features/Catalog/Seed/SeedCatalogCommand.cs`
- **Route**: `POST /catalog/seed` (exposed at `/api/catalog/seed`)
- **Authorization**:
  - In Development (`IHostEnvironment.IsDevelopment()`), allow anonymous loopback execution so the Aspire Dashboard `.WithHttpCommand(path: "/api/catalog/seed")` button can invoke it directly without a bearer token; in non-Development environments, require `InboxHeroPolicies.RequiresPlatformAdmin`.
- **Idempotent Seeding Logic**:
  1. Locate `Path.Combine(AppContext.BaseDirectory, "SeedData", "Templates")`.
  2. Enumerate each template subfolder and read `metadata.json`, `design.json`, and `template.html`.
  3. Upload `template.html` and `design.json` to Azure Blob Storage via `ICatalogStorageService`.
  4. Check if a `CatalogTemplate` with `Slug` (or `Id`) already exists in `TemplateCatalogDbContext`:
     - If not found: create via `CatalogTemplate.Create(...)`, call `MarkContentUpdated()`, and insert.
     - If found: call `UpdateMetadata(...)` and `MarkContentUpdated()`.
  5. Save changes to PostgreSQL and return `SeedCatalogResponse(int SeededCount, IReadOnlyList<string> Slugs)`.

#### C3. Create Catalog Read & `PlatformAdmin` Write Endpoints
- **Read Endpoints** (`.RequireAuthorization()` — accessible to all authenticated tenant users and `PlatformAdmin`):
  - `GET /catalog/templates` (`ListCatalogTemplatesEndpoint` + `ListCatalogTemplatesQuery`): Paginated list with optional `string? category` filter.
  - `GET /catalog/templates/{templateId:guid}` (`GetCatalogTemplateEndpoint` + `GetCatalogTemplateQuery`): Returns `CatalogTemplateResponse`.
  - `GET /catalog/templates/{templateId:guid}/content` (`GetCatalogTemplateContentEndpoint` + `GetCatalogTemplateContentQuery`): Returns `CatalogTemplateContentResponse(string Html, string? DesignJson)` from Azure Blob Storage.
- **Write Endpoints** (`.RequireAuthorization(InboxHeroPolicies.RequiresPlatformAdmin)` — **`PlatformAdmin` ONLY**):
  - `POST /catalog/templates` (`CreateCatalogTemplateEndpoint` + `CreateCatalogTemplateCommand`): Creates a new catalog template entry.
  - `PATCH /catalog/templates/{templateId:guid}` (`UpdateCatalogTemplateEndpoint` + `UpdateCatalogTemplateCommand`): Updates `Name`, `Category`, `Subject`, `Description`.
  - `PUT /catalog/templates/{templateId:guid}/content` (`UploadCatalogTemplateContentEndpoint` + `UploadCatalogTemplateContentCommand`): Validates `Html` (`[ValidHtml]`) and `DesignJson` (`[ValidJson]`), uploads both to `ICatalogStorageService`, and calls `template.MarkContentUpdated()`.
  - `DELETE /catalog/templates/{templateId:guid}` (`DeleteCatalogTemplateEndpoint` + `DeleteCatalogTemplateCommand`): Deletes blobs from `ICatalogStorageService` and removes the row from PostgreSQL.

---

### Stream D: Angular Frontend — Catalog Gallery, Tenant Cloning & `PlatformAdmin` Unlayer Editor (`InboxHero.Web`)

#### D1. Create `CatalogService` & Models
- **Files**:
  - `src/Web/InboxHero.Web/src/app/features/templates/models/template.model.ts`: Add `CatalogTemplate`, `CreateCatalogTemplateRequest`, and `UpdateCatalogTemplateRequest` interfaces.
  - `src/Web/InboxHero.Web/src/app/features/templates/catalog.service.ts`:
    - `getCatalogTemplates(page, pageSize, category?)` (`GET /catalog/templates`)
    - `getCatalogTemplate(id)` (`GET /catalog/templates/${id}`)
    - `getCatalogTemplateContent(id)` (`GET /catalog/templates/${id}/content`)
    - `createCatalogTemplate(request)` (`POST /catalog/templates`)
    - `updateCatalogTemplate(id, request)` (`PATCH /catalog/templates/${id}`)
    - `updateCatalogTemplateContent(id, html, designJson)` (`PUT /catalog/templates/${id}/content`)
    - `deleteCatalogTemplate(id)` (`DELETE /catalog/templates/${id}`)

#### D2. Catalog Gallery & "Use Template" Cloning Flow
- **Files**:
  - `src/Web/InboxHero.Web/src/app/features/templates/catalog/template-catalog.component.ts` (`.html`, `.scss`)
- **Features**:
  - Accessible from the Templates page via a **"Template Catalog"** tab or button (`/templates/catalog`).
  - Category filter chips (`All`, `Onboarding`, `Product`, `Newsletter`, `Promotional`, `Events`).
  - Card grid displaying each catalog template's Name, Category badge, Subject, Description, and an interactive **Preview** modal (`<iframe [srcdoc]="...">`).
  - **"Use Template" Button (For Tenant Users)**:
    1. Fetches `html` and `designJson` via `CatalogService.getCatalogTemplateContent(catalogTemplate.id)`.
    2. Calls `TemplatesService.createTemplate({ name: catalogTemplate.name, subject: catalogTemplate.subject, description: catalogTemplate.description, isVisualTemplate: true, isDraft: true })`.
    3. Calls `TemplatesService.updateTemplateContent(created.id, content.html, content.designJson)`.
    4. Navigates to `['/templates', created.id, 'editor']` so the tenant user immediately opens their cloned copy in Unlayer.

#### D3. `PlatformAdmin` Unlayer Editor for Catalog Templates
- **Files**:
  - `src/Web/InboxHero.Web/src/app/features/templates/catalog-editor/catalog-unlayer-editor.component.ts` (`.html`, `.scss`)
  - `src/Web/InboxHero.Web/src/app/features/templates/catalog-form/catalog-template-form-dialog.component.ts` (`.html`, `.scss`)
- **Features**:
  - Check `IdentityService` for the `PlatformAdmin` role (`isPlatformAdmin = computed(...)`).
  - When `isPlatformAdmin()` is `true`, display:
    - **"New Catalog Template"** button in the Catalog header.
    - **"Edit in Unlayer"** (`brush`), **"Edit Details"** (`edit`), and **"Delete"** (`delete`) buttons on each catalog card.
  - Route `/templates/catalog/:id/editor` loads Unlayer (`angular-email-editor`), loads `designJson` from `GET /api/catalog/templates/{id}/content`, and saves exported `{ html, design }` via `PUT /api/catalog/templates/{id}/content`.

---

## 5. Automated Testing & Verification Requirements

1. **Unit Tests (`tests/Services/InboxHero.TemplateCatalogService.Tests`)**:
   - Create `tests/Services/InboxHero.TemplateCatalogService.Tests/InboxHero.TemplateCatalogService.Tests.csproj` and add it to `InboxHero.sln`.
   - **`CatalogTemplateTests`**:
     - Verify `CatalogTemplate.Create` normalizes `Slug`, validates required fields (`Slug`, `Name`, `Category`), and initializes `HtmlBlobPath` and `DesignJsonBlobPath`.
     - Verify `UpdateMetadata` and `MarkContentUpdated` update properties and `LastModifiedAt`.
   - **`SeedCatalogCommandHandlerTests`**:
     - Verify `SeedCatalogCommandHandler` loads all 5 starter templates from `SeedData/Templates/`, uploads their HTML and Unlayer JSON to `ICatalogStorageService`, and idempotently upserts all 5 `CatalogTemplate` records into `TemplateCatalogDbContext` without duplicating rows on repeated invocations.
   - **Seed Assets Integrity Test**:
     - Verify every folder under `SeedData/Templates/` contains valid `metadata.json`, parseable Unlayer `design.json`, and valid `template.html` passing `ValidHtmlAttribute`.
2. **Verification Commands**:
   ```bash
   dotnet build InboxHero.sln --no-incremental
   dotnet test InboxHero.sln
   npm --prefix src/Web/InboxHero.Web run build
   ```
