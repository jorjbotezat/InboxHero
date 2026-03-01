# InboxHero — GitHub Copilot Instructions

> **Purpose**: This file is the single source of truth for AI-assisted development in this repository.
> Every Copilot session should use it to understand the dependency between C# models, Angular services,
> and the broader microservices architecture.

---

## 1. Project Overview

**InboxHero** is a distributed, event-driven **Email Marketing Platform** built on **.NET 10 + .NET Aspire** and Azure.

| Capability | Description |
|---|---|
| Contact Management | CRUD contacts with search (Elasticsearch) |
| Segmentation | Dynamic contact groups via Elasticsearch criteria queries |
| Email Templates | Versioned templates stored as HTML + BeeFree JSON in Blob Storage |
| Campaign Management | Lifecycle: Draft → Scheduled → Starting → Running → Paused → Completed / Cancelled / Failed |
| Email Sending | *(Planned)* Akka.NET-based high-throughput sender via Mailhog (dev) / SMTP |
| Analytics & Tracking | *(Planned)* Opens, clicks, bounces aggregated via Elasticsearch |

**Key design pillars**: DDD · CQRS · Vertical Slice Architecture · Outbox Pattern · Event-Driven (Kafka) · Polyglot persistence

---

## 2. Repository Layout

```
InboxHero/
├── src/
│   ├── Aspire/
│   │   ├── InboxHero.AppHost/          # .NET Aspire orchestrator — starts every service
│   │   └── InboxHero.Shared.Aspire/    # ResourceNames, TopicNames constants (shared by AppHost + services)
│   ├── Services/
│   │   ├── InboxHero.ApiGateway/               # YARP reverse proxy + OpenAPI aggregation + Scalar UI
│   │   ├── InboxHero.ContactManagementApi/      # REST; Cosmos DB; Kafka producer/consumer; Elasticsearch
│   │   ├── InboxHero.SegmentationService/       # REST + gRPC; Cosmos DB; Elasticsearch criteria engine
│   │   ├── InboxHero.EmailTemplateService/      # REST; SQL Server; Azure Blob Storage
│   │   ├── InboxHero.CampaignService/           # REST + gRPC; SQL Server; Redis; Kafka
│   │   ├── InboxHero.AzureFunctions/            # Cosmos DB trigger → Kafka; ES sync
│   │   └── InboxHero.CampaignService.AzureFunctions/ # Timer trigger → gRPC → Kafka CampaignStarting
│   ├── Shared/
│   │   ├── InboxHero.Shared/                    # Base entities, domain primitives, outbox abstractions
│   │   ├── InboxHero.Shared.Contracts/          # Cross-service DTOs + JSON source-gen context
│   │   └── InboxHero.Shared.Kernel/             # Domain event, AuditableEntity, ITenantContext
│   └── Web/
│       └── InboxHero.Web/                       # Angular 19 SPA
├── Directory.Build.props                        # net10.0, Nullable, TreatWarningsAsErrors
├── Directory.Packages.props                     # Central NuGet version management
└── global.json                                  # SDK 10.0.102
```

---

## 3. Backend (.NET)

### 3.1 Architecture Pattern — Vertical Slice + CQRS + DDD

Every service organises code by **feature slice**, not by layer:

```
Features/
└── Contacts/
    ├── Create/
    │   ├── CreateContactCommand.cs      # IRequest<Contact> + IRequestHandler (MediatR)
    │   └── CreateContactEndpoint.cs     # IEndpoint → MapPost("/contacts")
    ├── Get/
    ├── List/
    ├── Update/
    └── Delete/
```

- **Commands** mutate state and raise domain events (`AddDomainEvent(...)` on the aggregate).
- **Queries** read directly from `DbContext` and return DTOs.
- **MediatR** (v14) dispatches both; lifetime is `Scoped`.
- **Endpoints** are registered via `AddEndpoints(typeof(IMarker))` + `MapEndpoints()` using a minimal-API approach.

### 3.2 Domain Events & Outbox Pattern

Domain events are captured by `PublishDomainEventInterceptor` during `SaveChangesAsync` and persisted as `OutboxMessage` rows in the same transaction.

| Service | Outbox Store | Relay Mechanism |
|---|---|---|
| ContactManagementApi | Cosmos DB (`OutboxMessage` container) | Azure Functions Cosmos DB trigger (`PublishContactsEvents`) → Kafka `contact-events` |
| SegmentationService | Cosmos DB | Consumes `contact-events`; no outbox relay defined |
| EmailTemplateService | SQL Server (`OutboxMessages` table) | ⚠ Gap — no relay to `template-events` yet |
| CampaignService | SQL Server (`OutboxMessages` table) | ⚠ Gap — no relay to `campaigns-events` (Kafka event only from Azure Functions timer) |

### 3.3 API Patterns

All REST services expose:
- **OpenAPI** (`/openapi/v1.json`) via `Microsoft.AspNetCore.OpenApi`
- **Scalar UI** (via ApiGateway in development at `/scalar`)
- **Minimal API** endpoints (no controllers)

Inter-service communication:
- **gRPC** — SegmentationService exposes `listSegmentContacts.proto`; CampaignService calls it. CampaignService exposes `listCampaigns.proto` for the Azure Functions timer.
- **Kafka** — async event publishing/consuming via `Aspire.Confluent.Kafka`

### 3.4 Entity Framework Core Configuration

**EF Core version**: 10.0.2 (managed centrally in `Directory.Packages.props`)

#### Cosmos DB (ContactManagementApi, SegmentationService)

```csharp
// ContactManagementApi/Program.cs
options.UseCosmos(
    builder.Configuration.GetConnectionString(ResourceNames.ContactManagementDb)!,
    ResourceNames.CosmosDatabase.Contacts,        // "InboxHero.ContactsApi"
    op => {
        op.ConnectionMode(ConnectionMode.Gateway);
        op.LimitToEndpoint(true);
    });
options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
```

- Development: `await dbContext.Database.EnsureCreatedAsync()` (no migrations for Cosmos)
- Containers: `Contacts`, `OutboxMessage`

#### SQL Server (CampaignService, EmailTemplateService)

```csharp
options.UseSqlServer(builder.Configuration.GetConnectionString(ResourceNames.CampaignDb)!);
```

- Development: `await dbContext.Database.MigrateAsync()` runs pending migrations automatically
- Tables: domain aggregates + `OutboxMessages`

### 3.5 JSON Serialization

Services use **JSON source generation** (AOT-compatible):

```csharp
// Program.cs in each service
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Add(ServiceJsonContext.Default);
    options.SerializerOptions.TypeInfoResolverChain.Add(SharedContractsJsonContext.Default);
});
```

`DefaultIgnoreCondition = WhenWritingNull` + `PropertyNamingPolicy = CamelCase` — Angular models must use camelCase property names.

### 3.6 Kafka Topics

Defined in `InboxHero.Shared.Aspire/TopicNames.cs`:

| Constant | Topic Name | DLQ |
|---|---|---|
| `TopicNames.ContactEvents` | `contact-events` | `contact-events-dlq` |
| `TopicNames.SegmentEvents` | `segment-events` | `segment-events-dlq` |
| `TopicNames.TemplateEvents` | `template-events` | `template-events-dlq` |
| `TopicNames.CampaignEvents` | `campaigns-events` | `campaigns-events-dlq` |

Topics are auto-created by `EnsureTopicExists(kafka, TopicName)` in the AppHost.

### 3.7 Resource / Connection-String Names

All names are centralised in `InboxHero.Shared.Aspire/ResourceNames.cs`:

```csharp
ResourceNames.Kafka               = "kafka"
ResourceNames.Cosmos              = "cosmos"
ResourceNames.Elasticsearch       = "elasticsearch"
ResourceNames.Redis               = "redis"
ResourceNames.ContactManagementDb = "inboxHero-ContactManagementdb"
ResourceNames.SegmentationDb      = "inboxHero-SegmentationServicedb"
ResourceNames.EmailTemplateDb     = "inboxHero-EmailTemplatesdb"
ResourceNames.CampaignDb          = "inboxHero-CampaignDb"
ResourceNames.TemplateStorage     = "inboxHero-template-storage"

ResourceNames.Services.SegmentationService  = "inboxhero-segmentationservice"
ResourceNames.Services.EmailTemplateService = "inboxhero-emailtemplateservice"
ResourceNames.Services.CampaignService      = "inboxhero-campaignservice"

ResourceNames.CosmosDatabase.Contacts    = "InboxHero.ContactsApi"
ResourceNames.CosmosDatabase.Segmentation = "InboxHero.Segmentation"

ResourceNames.ElasticsearchIndex.Contacts = "contacts"
```

---

## 4. Frontend (Angular)

### 4.1 Version & Dependencies

| Package | Version |
|---|---|
| `@angular/core` | ^19.0.0 |
| `@angular/material` + `@angular/cdk` | ^19.0.0 |
| `rxjs` | ~7.8.0 |
| `typescript` | ~5.6.2 |
| `zone.js` | ~0.15.0 |

All components are **standalone** (`standalone: true`). No NgRx or Akita — state is managed locally with RxJS Observables and `ChangeDetectionStrategy.OnPush`.

### 4.2 Application Configuration (`app.config.ts`)

```typescript
export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(withInterceptors([apiInterceptor, errorInterceptor])),
    provideAnimations()
  ]
};
```

### 4.3 HTTP Interceptors

#### `api.interceptor.ts` — base URL injection

```typescript
export const apiInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith('http')) {
    const apiReq = req.clone({
      url: `${environment.apiUrl}${req.url}`,
      setHeaders: { 'Content-Type': 'application/json' }
    });
    return next(apiReq);
  }
  return next(req);
};
```

> All services call relative URLs (e.g., `/contacts`). The interceptor prepends `environment.apiUrl`.

#### `error.interceptor.ts` — global error handling

Catches `HttpErrorResponse`, maps status codes (400/401/403/404/500) to human-readable messages, and delegates to `NotificationService`.

### 4.4 Environment Files

| File | `apiUrl` | Used when |
|---|---|---|
| `src/environments/environment.ts` | `http://localhost:5000/api` | `ng serve` (development) |
| `src/environments/environment.prod.ts` | `/api` (relative) | Production Docker / nginx |

### 4.5 Development Proxy (`proxy.conf.json`)

```json
{ "/api": { "target": "http://localhost:5000", "secure": false, "changeOrigin": true } }
```

Proxies all `/api/*` requests to the ApiGateway on port 5000 during local `ng serve`.

### 4.6 Routing

| Path | Component (lazy-loaded) |
|---|---|
| `/dashboard` | `DashboardComponent` |
| `/contacts` | `CONTACTS_ROUTES` |
| `/segments` | `SEGMENTS_ROUTES` |
| `/templates` | `TEMPLATES_ROUTES` |
| `/campaigns` | `CAMPAIGNS_ROUTES` |
| `/settings` | `SettingsComponent` |
| `**` | redirects to `/dashboard` |

### 4.7 Project Structure

```
src/app/
├── core/
│   ├── interceptors/        api.interceptor.ts · error.interceptor.ts
│   └── models/              api-response.model.ts · paginated-result.model.ts
├── shared/
│   ├── components/          reusable UI (stat-card, etc.)
│   └── services/            notification.service.ts
└── features/
    ├── contacts/            contacts.service.ts · contact.model.ts
    ├── segments/            segments.service.ts · segment.model.ts
    ├── templates/           templates.service.ts · template.model.ts
    ├── campaigns/           campaigns.service.ts · campaign.model.ts
    ├── dashboard/
    └── settings/
```

---

## 5. Integration Reference — C# Models ↔ Angular Interfaces

This section is the **source of truth** for cross-layer DTO alignment. Both sides use camelCase JSON.

### 5.1 Contact

| C# (`Contact` aggregate / `CreateContactRequest`) | Angular (`contact.model.ts`) |
|---|---|
| `Guid Id` | `id: string` |
| `Guid TenantId` | `tenantId: string` |
| `EmailAddress Email` (value object → serialised as string) | `email: string` |
| `string? FirstName` | `firstName?: string` |
| `string? LastName` | `lastName?: string` |
| `DateTime CreatedAt` | `createdAt: string` |
| `DateTime? LastModifiedAt` | `lastModifiedAt?: string` |

**Create request** (`POST /api/contacts`):

| C# `CreateContactRequest` | Angular `CreateContactRequest` |
|---|---|
| `string Email` (Required, EmailAddress, MaxLength 255) | `email: string` |
| `string? FirstName` (MaxLength 100) | `firstName?: string` |
| `string? LastName` (MaxLength 100) | `lastName?: string` |

**Update request** (`PUT /api/contacts/{id}`):

| C# `UpdateContactRequest` | Angular `UpdateContactRequest` |
|---|---|
| `string? FirstName` | `firstName?: string` |
| `string? LastName` | `lastName?: string` |

---

### 5.2 Segment

| C# | Angular (`segment.model.ts`) |
|---|---|
| `Guid Id` | `id: string` |
| `Guid TenantId` | `tenantId: string` |
| `string Name` | `name: string` |
| `Criteria Criteria` | `criteria: Criteria` |
| `int ContactCount` | `contactCount: number` |
| `DateTime? ContactCountUpdatedAt` | `contactCountUpdatedAt?: string` |
| `DateTime CreatedAt` | `createdAt: string` |
| `DateTime? LastModifiedAt` | `lastModifiedAt?: string` |

**Criteria** (recursive, used in both C# and Angular):

| Field | C# type | Angular type |
|---|---|---|
| `Field` | `string?` | `field?: string` |
| `Value` | `string?` | `value?: string` |
| `Operation` | `CriteriaOperation` enum | `CriteriaOperation` string union |
| `SegmentOperation` | `SegmentOperation` enum | `SegmentOperation` string union |
| `SubCriteria` | `List<Criteria>?` | `subCriteria?: Criteria[]` |

**Angular union types**:
```typescript
type CriteriaOperation = 'Equals' | 'Contains' | 'StartsWith' | 'EndsWith' | 'GreaterThan' | 'LessThan';
type SegmentOperation  = 'And' | 'Or';
```

---

### 5.3 Email Template

| C# | Angular (`template.model.ts`) |
|---|---|
| `Guid Id` | `id: string` |
| `Guid TenantId` | `tenantId: string` |
| `string Name` | `name: string` |
| `string? Description` | `description?: string` |
| `string? Subject` | `subject?: string` |
| `bool IsDraft` | `isDraft: boolean` |
| `bool IsDeleted` | `isDeleted: boolean` |
| `DateTime? PublishedAt` | `publishedAt?: string` |
| `DateTime CreatedAt` | `createdAt: string` |
| `DateTime? LastModifiedAt` | `lastModifiedAt?: string` |

**Create request** (`POST /api/templates`):

| C# `CreateTemplateRequest` | Angular `CreateTemplateRequest` |
|---|---|
| `string Name` | `name: string` |
| `string? Subject` | `subject?: string` |
| `string? Description` | `description?: string` |
| `bool? IsBeeFreeTemplate` | `isBeeFreeTemplate?: boolean` |
| `bool? IsDraft` | `isDraft?: boolean` |

---

### 5.4 Campaign

| C# | Angular (`campaign.model.ts`) |
|---|---|
| `Guid Id` | `id: string` |
| `Guid TenantId` | `tenantId: string` |
| `string Name` | `name: string` |
| `Guid TemplateId` | `templateId: string` |
| `Guid SegmentId` | `segmentId: string` |
| `string FromName` | `fromName: string` |
| `string FromEmail` | `fromEmail: string` |
| `string Subject` | `subject: string` |
| `CampaignStatus Status` | `status: CampaignStatus` |
| `DateTime? ScheduledAt` | `scheduledAt?: string` |
| `DateTime? CompletedAt` | `completedAt?: string` |
| `int TotalRecipients` | `totalRecipients: number` |
| `int EmailsSent` | `emailsSent: number` |
| `int EmailsFailed` | `emailsFailed: number` |
| `DateTime CreatedAt` | `createdAt: string` |
| `DateTime? LastModifiedAt` | `lastModifiedAt?: string` |

**Angular `CampaignStatus` union**:
```typescript
type CampaignStatus = 'Draft' | 'Scheduled' | 'Running' | 'Paused' | 'Completed' | 'Cancelled';
```
> Note: The C# `CampaignStatus` enum also has `Starting` and `Failed` — update the Angular union when those states become visible in the UI.

**Schedule request** (`POST /api/campaigns/{id}/schedule`):

| C# `ScheduleCampaignRequest` | Angular `ScheduleCampaignRequest` |
|---|---|
| `DateTime ScheduledAt` | `scheduledAt: string` (ISO 8601) |

---

### 5.5 Shared Pagination

Both layers use an identical pagination contract:

```csharp
// C# (InboxHero.Shared.Contracts)
public record PaginatedResult<T>(
    IEnumerable<T> Items, int Page, int PageSize,
    int TotalCount, int TotalPages,
    bool HasPreviousPage, bool HasNextPage);
```

```typescript
// Angular (core/models/paginated-result.model.ts)
export interface PaginatedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}
```

Default page size used in Angular services: `pageSize = 50`.

---

## 6. Integration — CORS, Gateway Routing & API Base URLs

### 6.1 CORS (ApiGateway)

The YARP API Gateway (`InboxHero.ApiGateway/Program.cs`) applies a permissive CORS policy for Angular development:

```csharp
policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader();
```

Individual microservices do **not** need their own CORS policy; they are internal and reached only via the gateway.

### 6.2 YARP Route → Service Mapping

| Angular service calls | Gateway route match | Backend cluster |
|---|---|---|
| `GET /api/contacts/**` | `contacts-route` | `https://inboxhero-contactmanagement` |
| `GET /api/segments/**` | `segments-route` | `https://inboxhero-segmentationservice` |
| `GET /api/templates/**` | `templates-route` | `https://inboxhero-emailtemplateservice` |
| `GET /api/campaigns/**` | `campaigns-route` | `https://inboxhero-campaignservice` |

OpenAPI specs are also proxied:
- `/openapi/contacts/**` → ContactManagementApi's `/openapi/**`
- Same pattern for `segments`, `templates`, `campaigns`

### 6.3 Angular → Gateway URL Flow

```
Angular service (relative URL)
  └─ /contacts
      ↓  api.interceptor prepends environment.apiUrl
  http://localhost:5000/api/contacts
      ↓  YARP matches contacts-route
  https://inboxhero-contactmanagement/contacts   (Aspire service discovery)
```

---

## 7. Development Workflow

### 7.1 Prerequisites

| Tool | Version |
|---|---|
| .NET SDK | 10.0.102 (pinned in `global.json`) |
| Docker Desktop | latest (required by Aspire for containers) |
| Node.js | 20 LTS or later |

### 7.2 Run the Full Stack (recommended)

```bash
# From the repository root — starts ALL services via Aspire
dotnet run --project src/Aspire/InboxHero.AppHost
```

Aspire provisions and starts:

| Resource | Dev URL |
|---|---|
| Aspire Dashboard | http://localhost:18888 |
| Angular SPA | http://localhost:4200 |
| API Gateway (YARP) | http://localhost:5000 |
| Scalar API docs | http://localhost:5000/scalar |
| Cosmos DB Emulator (data explorer) | http://localhost:8081/_explorer |
| Kafka UI | http://localhost:8082 (varies) |
| Kibana | http://localhost:5601 |
| Redis Insight | auto-assigned |

`npm install` is run automatically for the Angular project by the AppHost build target before startup.

### 7.3 Run Services Individually

```bash
# API Gateway
dotnet run --project src/Services/InboxHero.ApiGateway

# Contact Management
dotnet run --project src/Services/InboxHero.ContactManagementApi

# Segmentation
dotnet run --project src/Services/InboxHero.SegmentationService

# Email Templates
dotnet run --project src/Services/InboxHero.EmailTemplateService

# Campaign
dotnet run --project src/Services/InboxHero.CampaignService

# Angular (with dev proxy → http://localhost:5000)
cd src/Web/InboxHero.Web
npm install
npm start          # ng serve --port 4200 --host 0.0.0.0
```

### 7.4 Build & Test

```bash
# Build entire solution
dotnet build

# Run all tests
dotnet test

# Angular unit tests
cd src/Web/InboxHero.Web && npm test

# Angular lint
cd src/Web/InboxHero.Web && npm run lint

# Angular production build
cd src/Web/InboxHero.Web && npm run build
```

### 7.5 Database Migrations (SQL Server services)

```bash
# Add a new migration (example: CampaignService)
dotnet ef migrations add <MigrationName> \
  --project src/Services/InboxHero.CampaignService \
  --startup-project src/Services/InboxHero.CampaignService

# Apply migrations manually (auto-applied in Development via MigrateAsync)
dotnet ef database update \
  --project src/Services/InboxHero.CampaignService \
  --startup-project src/Services/InboxHero.CampaignService
```

Cosmos DB containers are created automatically with `EnsureCreatedAsync()` in development — no migrations needed.

### 7.6 Environment Secrets

| Environment | Mechanism |
|---|---|
| Development | .NET Aspire injects all connection strings automatically from emulated resources (Cosmos Emulator, Azurite, local Kafka, SQL Server container). No manual secrets required. |
| Development (optional overrides) | .NET [User Secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets) — `dotnet user-secrets set "ConnectionStrings:kafka" "..."` in the service project |
| Production | Azure Key Vault (intended); environment variables injected by the container host |

Connection strings are consumed via:
```csharp
builder.Configuration.GetConnectionString(ResourceNames.<ResourceName>)
```

The Aspire AppHost registers all emulated resources and their connection strings **automatically** — services never need hard-coded connection strings.

---

## 8. Implementation Status & Known Gaps

| Area | Status | Notes |
|---|---|---|
| Contact Service | ✅ Complete | Cosmos + Outbox + Kafka + Elasticsearch |
| Segmentation Service | ✅ Complete | Cosmos + Elasticsearch criteria engine + gRPC |
| Email Template Service | ⚠️ Partial | SQL + Blob storage OK; no Kafka outbox relay for `template-events` |
| Campaign Service | ⚠️ Partial | SQL + gRPC OK; Redis wired but not used; no outbox relay to Kafka |
| Campaign Orchestration (AF) | ⚠️ Partial | Timer + gRPC + Kafka trigger OK; no idempotency; no Redis freeze |
| Email Sending Service | ❌ Not implemented | Akka.NET-based high-throughput sender (planned) |
| Analytics & Tracking | ❌ Not implemented | Opens, clicks, Elasticsearch aggregation (planned) |
| Redis usage | ⚠️ Wired only | Added to AppHost + CampaignService reference but not consumed |
| Authentication | ❌ Not implemented | Future: Azure AD B2C or IdentityServer |

---

## 9. Adding a New Feature — Checklist for Copilot

When adding a new API resource that spans both C# and Angular:

1. **C# Domain** — Add aggregate in `Domain/` inheriting `AuditableEntity`, raise domain events.
2. **C# Slice** — Add `Features/<Resource>/<Operation>/` folder with `Command.cs` + `Endpoint.cs`.
3. **C# Request DTO** — Define `CreateXxxRequest` record with `[Required]` / `[MaxLength]` validation attributes.
4. **JSON context** — Register new types in the service's `[JsonSerializable]` source-gen context.
5. **Angular model** — Mirror the C# response shape in `features/<resource>/models/<resource>.model.ts` using camelCase.
6. **Angular service** — Add a service in `features/<resource>/<resource>.service.ts` with relative URLs (e.g., `this.http.get('/resource')`).
7. **YARP gateway** — Add a new route + cluster in `src/Services/InboxHero.ApiGateway/appsettings.json` if serving a new microservice.
8. **Aspire AppHost** — Wire the new service in `src/Aspire/InboxHero.AppHost/Program.cs` with `.WithReference(...)`.
9. **ResourceNames** — Add connection string / service name constants to `InboxHero.Shared.Aspire/ResourceNames.cs`.
