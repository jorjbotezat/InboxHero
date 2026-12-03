# ADR 0001: .NET Aspire Orchestration, YARP API Gateway, and Multi-Tenant Keycloak RBAC

- **Status:** Accepted
- **Date:** 2026-12-03
- **Services Affected:** `InboxHero.AppHost`, `InboxHero.ServiceDefaults`, `InboxHero.ApiGateway`, `InboxHero.Shared`, and all backend domain microservices (`ContactManagementApi`, `SegmentationService`, `EmailTemplateService`, `AnalyticsService`, `CampaignService`, `EmailSendingService`, `EngagementProjectionService`, `TenantManagementService`, `TemplateCatalogService`), `InboxHero.AzureFunctions`, `InboxHero.CampaignService.AzureFunctions`, `InboxHero.Web`

---

## 1. Context & Problem Statement

InboxHero is a multi-tenant email-marketing platform composed of **10 .NET 11 microservices** (9 domain services plus the API Gateway), **2 Azure Functions projects**, an **Angular 22 SPA**, and **8 stateful backing infrastructure components** (Keycloak, Apache Kafka, Elasticsearch, Redis, Azure Cosmos DB, SQL Server, PostgreSQL with `pgvector`, Azurite Blob/Table Storage, Azure App Configuration, and Mailpit).

Without a unified orchestration, gateway, and identity architecture, three severe operational and security problems arise:

1. **Local & Cloud Composition Drift:** Wiring ports, connection strings, Kafka topic provisioning, OpenTelemetry pipelines, health checks, and resilience policies manually across 12+ .NET processes and 10+ containers is error-prone and breaks developer onboarding.
2. **Fragmented API Surface:** Exposing 9 independent microservice ports directly to the Angular SPA forces complex CORS rules, multiple client base URLs, and scattered Swagger/OpenAPI endpoints.
3. **Cross-Tenant Privilege Escalation:** In a shared multi-tenant platform, a user may belong to multiple workspaces (tenants) with different roles in each (e.g., `TenantOwner` in Tenant A, `Analyst` in Tenant B, and no membership at all in Tenant C). A naive implementation that only checks JWT validity or trusts a client-supplied `X-Tenant-Id` header without cross-checking tenant-scoped roles would allow trivial cross-tenant data access or privilege escalation.

---

## 2. Decision & Architecture

We standardize on three tightly integrated platform pillars:

1. **`.NET Aspire` (`InboxHero.AppHost` + `InboxHero.ServiceDefaults`)** as the single source of truth for service topology, container lifecycle, automated Kafka topic creation, service discovery, HTTP resilience, and OpenTelemetry instrumentation.
2. **`InboxHero.ApiGateway` (YARP + `OpenApiAggregator` + Scalar)** as the single ingress edge for the Angular SPA and API consumers, dynamically merging microservice OpenAPI specs into one interactive reference.
3. **Keycloak JWT + Group-Path Tenant RBAC (`TenantMiddleware` + `TenantGroupRoleParser` + `TenantRoleHandler`)** to enforce tenant isolation and least-privilege role authorization on every request.

### Architecture Overview

```mermaid
flowchart TB
    Browser["Angular 22 SPA (localhost:4200)"] -->|"HTTPS + Bearer JWT + X-Tenant-Id"| GW["InboxHero.ApiGateway (YARP :5000 / :5001)"]
    Keycloak["Keycloak IdP (:18080, realm: inboxhero)"] -.->|"OIDC / JWKS + groups + realm_access"| Browser
    Keycloak -.->|"JWT Signature & Issuer Validation"| GW

    subgraph Aspire["Aspire Orchestration & Service Discovery"]
        GW -->|"https://inboxhero-contactmanagement"| Contacts["ContactManagementApi (:5100/:5101)"]
        GW -->|"https://inboxhero-segmentationservice"| Segments["SegmentationService (:5102/:5103)"]
        GW -->|"https://inboxhero-emailtemplateservice"| Templates["EmailTemplateService (:5104/:5105)"]
        GW -->|"https://inboxhero-campaignservice"| Campaigns["CampaignService (:5108/:5109)"]
        GW -->|"https://inboxhero-analyticsservice"| Analytics["AnalyticsService (:5106/:5107)"]
        GW -->|"https://inboxhero-tenantmanagementservice"| Tenants["TenantManagementService (:5114/:5115)"]
        GW -->|"https://inboxhero-templatecatalogservice"| Catalog["TemplateCatalogService (:5116/:5117)"]
        GW -->|"OpenAPI Fetch (/openapi/v1.json)"| OpenApi["OpenApiAggregator + Scalar UI"]
    end

    subgraph Workers["Background / Event-Driven Services"]
        Sending["EmailSendingService (:5110/:5111)"]
        Projection["EngagementProjectionService (:5112/:5113)"]
        AzFn["InboxHero.AzureFunctions (:7071)"]
        CampFn["InboxHero.CampaignService.AzureFunctions (:7072)"]
    end

    OTEL["Aspire Dashboard (OTLP Logs, Traces, Metrics)"]
    Aspire -.-> OTEL
    Workers -.-> OTEL
```

### Pillar 1: .NET Aspire Orchestration & `ServiceDefaults`

In [`Program.cs`](../../src/Aspire/InboxHero.AppHost/Program.cs), the AppHost declares the full distributed topology using strongly-typed resource identifiers from [`ResourceNames.cs`](../../src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs) and [`TopicNames.cs`](../../src/Aspire/InboxHero.Shared.Aspire/TopicNames.cs):

- **Application Projects:**
  - 9 domain microservices (`AddDotnetProject`), `InboxHero.ApiGateway` (`5000`/`5001`), 2 Azure Functions projects (`InboxHero.AzureFunctions` on `7071`, `InboxHero.CampaignService.AzureFunctions` on `7072`), and the Angular 22 SPA (`AddJavaScriptApp("inboxhero-web", ..., "start:aspire")` on `4200`/`4201`).
  - An Aspire DevTunnel (`inboxhero-gateway`) exposes the gateway HTTPS endpoint for external webhook/email tracking testing.
- **Persistent Infrastructure Containers:**
  - **Keycloak** (`18080`, imports `./keycloak` realm & custom themes), **Kafka** (`9092` + Kafka UI `8080`), **Elasticsearch** (`9200` + Kibana `5601`), **Redis** (`6379` + RedisInsight `5540`), **Cosmos DB Emulator** (`8081`), **SQL Server** (`1433`), **PostgreSQL `pgvector/pgvector:pg17`** (`5432` + PgWeb `8082`), **Azurite** (`inboxHero-storage` providing blobs and tables), **Azure App Configuration Emulator**, and **Mailpit** (`8025` HTTP UI / `1025` SMTP).
- **Automated Kafka Topic Provisioning:**
  - Services declare topic dependencies via `.EnsureTopicExists(kafka, TopicNames.*)` in [`KafkaExtensions.cs`](../../src/Aspire/InboxHero.AppHost/Kafka/KafkaExtensions.cs), attaching `KafkaTopicRequestAnnotation` metadata to the resource model.
  - At startup, [`KafkaTopicLifecycleHook.cs`](../../src/Aspire/InboxHero.AppHost/Kafka/KafkaTopicLifecycleHook.cs) subscribes to `AfterResourcesCreatedEvent` and uses Confluent's `AdminClientBuilder` (with retry/backoff) to idempotently create every declared topic and DLQ before services consume them.
- **Keycloak Wiring:**
  - [`KeycloakExtensions.cs`](../../src/Aspire/InboxHero.AppHost/Keycloak/KeycloakExtensions.cs) provides `WithKeycloakAuth(...)` and `WithKeycloakAdminApi(...)`, injecting `Keycloak__auth-server-url` dynamically from the Keycloak container endpoint so `JwtBearer` uses the exact runtime authority.
- **Shared Cross-Cutting Defaults (`InboxHero.ServiceDefaults`):**
  - Every microservice invokes `builder.AddServiceDefaults()` and `app.MapDefaultEndpoints()` from [`Extensions.cs`](../../src/Aspire/InboxHero.ServiceDefaults/Extensions.cs), automatically registering:
    1. **OpenTelemetry (`ConfigureOpenTelemetry`):** Exports structured logs (with scopes and formatted messages), traces (`AspNetCore`, `HttpClient`, application `ActivitySource`), and metrics (`InboxHero.*` custom meters, `AspNetCore`, `HttpClient`, `Runtime`) via OTLP when `OTEL_EXPORTER_OTLP_ENDPOINT` is configured.
    2. **Service Discovery & Resilience:** Registers `AddServiceDiscovery()` and configures all `HttpClient` instances with `AddStandardResilienceHandler()` and `AddServiceDiscovery()`.
    3. **Health Checks:** Maps `/health` (readiness) and `/alive` (`live`-tagged liveness) in development.
    4. **Global Exception Handling (`ConfigureGlobalErrorHandlings`):** Registers an ordered `IExceptionHandler` chain (`ValidationException` → `BadRequestException` → `NotFoundException` → `ConflictException` → `ForbiddenException` → `DomainException` → `GlobalExceptionHandler`) backed by RFC 7807 `ProblemDetails`.
    5. **Shared Serialization & Tenant Context:** Chains `SharedContractsJsonContext.Default` + `JsonStringEnumConverter` and registers `AddTenantContext()`.

### Pillar 2: YARP API Gateway & Dynamic OpenAPI Aggregation

[`InboxHero.ApiGateway/Program.cs`](../../src/Services/InboxHero.ApiGateway/Program.cs) acts as the single public HTTP entry point:

1. **YARP Routing & Service Discovery:** [`appsettings.json`](../../src/Services/InboxHero.ApiGateway/appsettings.json) maps path prefixes (`/api/contacts/{**catch-all}`, `/api/segments/{**catch-all}`, `/api/templates/{**catch-all}`, `/api/campaigns/{**catch-all}`, `/api/analytics/{**catch-all}`, `/api/tenant-management/{**catch-all}`, `/api/catalog/{**catch-all}`, and `/openapi/*`) to logical Aspire cluster addresses (`https://inboxhero-contactmanagement`, etc.). `AddReverseProxy().LoadFromConfig(...).AddServiceDiscoveryDestinationResolver()` resolves those logical hostnames dynamically via Aspire service discovery.
2. **Gateway-Level Policy & Public Exceptions:**
   - Most routes enforce `"AuthorizationPolicy": "Default"` (authenticated JWT required at the gateway edge before forwarding).
   - Explicitly public routes bypass auth at the gateway:
     - `/api/images/{**catch-all}` (`"AuthorizationPolicy": "Anonymous"`, `"CorsPolicy": "PublicImages"`) so rendered HTML emails and the Unlayer editor iframe can load uploaded template images.
     - `/api/tenant-management/invitations/{**catch-all}` (`"AuthorizationPolicy": "Anonymous"`) so invited users can inspect and accept invitations prior to login.
     - `/api/exports/{area}/{jobId:guid}/download` mapped directly on the gateway in [`ExportDownloadEndpointExtensions.cs`](../../src/Services/InboxHero.ApiGateway/Extensions/ExportDownloadEndpointExtensions.cs) using HMAC-SHA256 signed query parameters (`tenantId`, `fileName`, `expires`, `sig`) to stream files from Azure Blob Storage without requiring browser Bearer headers on `<a download>` links.
   - A small inline middleware handles Chrome's **Private Network Access** preflight (`Access-Control-Request-Private-Network` → `Access-Control-Allow-Private-Network: true`) so `editor.unlayer.com` can fetch localhost assets during development.
3. **Aggregated OpenAPI & Scalar UI:**
   - [`OpenApiAggregator.cs`](../../src/Services/InboxHero.ApiGateway/OpenApi/OpenApiAggregator.cs) reads YARP's `IProxyConfigProvider` at runtime, filters for `*-route` entries, fetches each downstream service's `/openapi/v1.json`, merges all `paths` and `tags`, prefixes every component schema key with `{ServiceName}{SchemaName}` to eliminate schema name collisions across bounded contexts, and caches the unified OpenAPI 3.0.1 document in `IMemoryCache` for 5 minutes (invalidatable via `POST /openapi/refresh` in [`OpenApiEndpointExtensions.cs`](../../src/Services/InboxHero.ApiGateway/Extensions/OpenApiEndpointExtensions.cs)).
   - [`ScalarEndpointExtensions.cs`](../../src/Services/InboxHero.ApiGateway/Extensions/ScalarEndpointExtensions.cs) exposes the merged specification in Scalar UI (`/scalar/v1`).

### Pillar 3: Multi-Tenant Isolation & Keycloak RBAC Flow

Every authenticated backend request passes through a strict three-stage identity pipeline configured via `AddInboxHeroAuth` ([`AuthServiceCollectionExtensions.cs`](../../src/Shared/InboxHero.Shared/Auth/AuthServiceCollectionExtensions.cs)) and `UseTenantContext` (`UseAuthentication()` → `UseTenantContext()` → `UseAuthorization()`):

```mermaid
sequenceDiagram
    autonumber
    participant Client as Angular SPA / API Client
    participant GW as ApiGateway (YARP)
    participant Svc as Domain Microservice
    participant KCT as KeycloakRolesClaimsTransformation
    participant TM as TenantMiddleware
    participant AuthZ as TenantRoleHandler

    Client->>GW: Request + Bearer JWT + X-Tenant-Id
    GW->>GW: Validate JWT (Default Policy)
    GW->>Svc: Forward Request + Headers
    Svc->>KCT: Flatten realm_access.roles -> ClaimTypes.Role
    Svc->>TM: InvokeAsync(HttpContext, CurrentTenantContext)
    alt Infrastructure / Anonymous / gRPC
        TM-->>Svc: Skip tenant resolution
    else PlatformAdmin Role
        TM->>TM: Require non-empty X-Tenant-Id header
        TM->>Svc: SetTenantId(header), SetRoles([PlatformAdmin])
    else Regular User
        TM->>TM: Parse "groups" claims (/tenants/{tenantId}/{role})
        TM->>TM: Resolve X-Tenant-Id (or auto-inject if 1 tenant)
        TM->>TM: ExtractRolesForTenant(groups, resolvedTenantId)
        alt No assignable roles for resolvedTenantId
            TM-->>Client: 403 Forbidden (blocks cross-tenant access)
        else Valid roles found
            TM->>Svc: SetTenantId(tenantId), SetRoles(roles)
        end
    end
    Svc->>AuthZ: Evaluate InboxHeroPolicies (TenantRoleRequirement)
    AuthZ-->>Svc: Succeed if PlatformAdmin or ITenantContext.Roles intersects Policy
```

Key implementation invariants in `InboxHero.Shared`:

- **Realm Role Flattening:** Keycloak emits realm roles inside a nested JSON claim `realm_access: { "roles": [...] }`. [`KeycloakRolesClaimsTransformation.cs`](../../src/Shared/InboxHero.Shared/Auth/KeycloakRolesClaimsTransformation.cs) deserializes `realm_access` and clones a `ClaimsPrincipal` with standard `ClaimTypes.Role` claims so `User.IsInRole(InboxHeroRoles.PlatformAdmin)` and ASP.NET Core `RequireRole()` work natively.
- **Canonical Group Path Parsing:** [`TenantGroupRoleParser.cs`](../../src/Shared/InboxHero.Shared/Auth/TenantGroupRoleParser.cs) enforces the exact Keycloak group membership format `/tenants/{tenantId}/{role}` (4 slash-delimited segments, non-empty `Guid`, and role validated against the 5 assignable tenant roles in [`InboxHeroRoles.cs`](../../src/Shared/InboxHero.Shared/Auth/InboxHeroRoles.cs): `TenantOwner`, `CampaignManager`, `TemplateDesigner`, `ContactManager`, `Analyst`). Legacy `memberships` JSON claims are supported as a backward-compatibility fallback with warning logs.
- **Anti-Spoofing Tenant Resolution:** In [`TenantMiddleware.cs`](../../src/Shared/InboxHero.Shared/TenantContext/TenantMiddleware.cs):
  - If `X-Tenant-Id` is omitted and the user belongs to **exactly one** tenant, that `TenantId` is auto-injected; multi-tenant users must supply `X-Tenant-Id` or receive `400 Bad Request`.
  - Crucially, `ExtractRolesForTenant(groupPaths, tenantId)` filters roles strictly for the **resolved** `tenantId`. If a user holds `TenantOwner` in Tenant A and passes `X-Tenant-Id: <Tenant B>` where they have zero roles, `roles.Count == 0` triggers an immediate `403 Forbidden`.
  - `PlatformAdmin` is a global Keycloak realm role: it bypasses group membership checks (requiring an explicit `X-Tenant-Id` header so administrative actions remain tenant-scoped) and is honored by [`TenantRoleHandler.cs`](../../src/Shared/InboxHero.Shared/Auth/TenantRoleHandler.cs).
  - Infrastructure and intentionally public endpoints (`/health`, `/alive`, `/openapi`, `/swagger`, `/scalar`, `/api/t`, `/api/images`, `/api/admin`, `/admin`, `application/grpc`, and `[AllowAnonymous]`) bypass `TenantMiddleware`.
- **Policy Enforcement:** Endpoints declare policies from [`InboxHeroPolicies.cs`](../../src/Shared/InboxHero.Shared/Auth/InboxHeroPolicies.cs) (e.g., `RequiresCampaignManagerOrTenantOwner`, `RequiresTemplateReader`, `RequiresContactManager`), which [`TenantRoleHandler.cs`](../../src/Shared/InboxHero.Shared/Auth/TenantRoleHandler.cs) checks solely against the request-scoped `ITenantContext.Roles` ([`ITenantContext.cs`](../../src/Shared/InboxHero.Shared/TenantContext/ITenantContext.cs), [`CurrentTenantContext.cs`](../../src/Shared/InboxHero.Shared/TenantContext/CurrentTenantContext.cs)).

---

## 3. Trade-Offs & Alternatives Considered

| Choice | Alternative Considered | Rationale & Trade-Offs |
| :--- | :--- | :--- |
| **`.NET Aspire` AppHost** | Hand-maintained `docker-compose.yml` + `launchSettings.json` | **Why chosen:** Single C# graph provides compile-time resource naming (`ResourceNames`), automatic OpenTelemetry wiring, health/wait ordering, and custom lifecycle hooks (`KafkaTopicLifecycleHook`). **Caveat:** Requires Aspire SDK/workload tooling locally and translates to container/Helm/Azure manifests at deploy time. |
| **YARP + Custom `OpenApiAggregator`** | Nginx/Envoy reverse proxy + static OpenAPI files, or exposing each microservice directly | **Why chosen:** YARP integrates natively with Aspire Service Discovery and ASP.NET Core auth policies (`Default` vs `Anonymous`), while `OpenApiAggregator` auto-discovers routes without manual spec stitching. **Caveat:** Schema prefixing (`{ServiceName}{SchemaName}`) assumes `$ref` targets remain consistent or are inspected per endpoint; gateway becomes a single hop on the critical path. |
| **Keycloak `groups` (`/tenants/{tenantId}/{role}`) + `TenantMiddleware`** | Custom tenant-membership database lookup on every API request | **Why chosen:** Zero database/RPC calls during request authentication—every microservice validates tenant membership and roles statelessly from the signed JWT and `X-Tenant-Id` header. **Caveat:** Role changes or tenant revocations in `TenantManagementService` take effect once the short-lived access token expires/refreshes, and JWT size scales with the number of tenant memberships per user. |

---

## 4. Key Code References

| Component | Purpose | File |
| :--- | :--- | :--- |
| Aspire Distributed App Graph | Orchestrates all services, databases, Keycloak, Kafka, ES, Redis, Azurite, Mailpit, and Angular SPA | [`Program.cs`](../../src/Aspire/InboxHero.AppHost/Program.cs) |
| Kafka Topic Lifecycle Hook | Creates declared Kafka topics & DLQs on `AfterResourcesCreatedEvent` | [`KafkaTopicLifecycleHook.cs`](../../src/Aspire/InboxHero.AppHost/Kafka/KafkaTopicLifecycleHook.cs) |
| Keycloak Aspire Wiring | Injects runtime `Keycloak__auth-server-url` & Admin API URLs | [`KeycloakExtensions.cs`](../../src/Aspire/InboxHero.AppHost/Keycloak/KeycloakExtensions.cs) |
| Shared Resource & Topic Constants | Canonical Aspire resource, DB, ES index, and Kafka topic names | [`ResourceNames.cs`](../../src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs), [`TopicNames.cs`](../../src/Aspire/InboxHero.Shared.Aspire/TopicNames.cs) |
| Service Defaults | OpenTelemetry, service discovery, HTTP resilience, health checks, global exception handlers | [`Extensions.cs`](../../src/Aspire/InboxHero.ServiceDefaults/Extensions.cs) |
| API Gateway Host & YARP Routes | Reverse proxy, CORS, PNA preflight, auth policies, export download | [`Program.cs`](../../src/Services/InboxHero.ApiGateway/Program.cs), [`appsettings.json`](../../src/Services/InboxHero.ApiGateway/appsettings.json) |
| OpenAPI Aggregator & Scalar | Dynamically merges service OpenAPI specs and serves Scalar UI | [`OpenApiAggregator.cs`](../../src/Services/InboxHero.ApiGateway/OpenApi/OpenApiAggregator.cs), [`ScalarEndpointExtensions.cs`](../../src/Services/InboxHero.ApiGateway/Extensions/ScalarEndpointExtensions.cs) |
| Signed Export Download | HMAC-SHA256 verified anonymous blob streaming at the gateway | [`ExportDownloadEndpointExtensions.cs`](../../src/Services/InboxHero.ApiGateway/Extensions/ExportDownloadEndpointExtensions.cs) |
| Auth Setup & Policies | Configures Keycloak JWT, claims transformation, and tenant policies | [`AuthServiceCollectionExtensions.cs`](../../src/Shared/InboxHero.Shared/Auth/AuthServiceCollectionExtensions.cs), [`InboxHeroPolicies.cs`](../../src/Shared/InboxHero.Shared/Auth/InboxHeroPolicies.cs), [`InboxHeroRoles.cs`](../../src/Shared/InboxHero.Shared/Auth/InboxHeroRoles.cs) |
| Claims Transformation & Group Parser | Flattens `realm_access.roles` and parses `/tenants/{tenantId}/{role}` | [`KeycloakRolesClaimsTransformation.cs`](../../src/Shared/InboxHero.Shared/Auth/KeycloakRolesClaimsTransformation.cs), [`TenantGroupRoleParser.cs`](../../src/Shared/InboxHero.Shared/Auth/TenantGroupRoleParser.cs) |
| Tenant Resolution & Auth Handler | Enforces `X-Tenant-Id` membership & evaluates `TenantRoleRequirement` | [`TenantMiddleware.cs`](../../src/Shared/InboxHero.Shared/TenantContext/TenantMiddleware.cs), [`TenantRoleHandler.cs`](../../src/Shared/InboxHero.Shared/Auth/TenantRoleHandler.cs), [`CurrentTenantContext.cs`](../../src/Shared/InboxHero.Shared/TenantContext/CurrentTenantContext.cs) |
