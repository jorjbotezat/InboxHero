# Architecture Overview: Authentication & Authorization

This document outlines the design for the InboxHero security layer using **Keycloak** as the Identity Provider (IdP).

## 1. Identity Model
We utilize a **Single Realm** approach to allow users to have a single identity while belonging to multiple tenants.

### Tenant Mapping
*   **Tenant Role Groups**: Assignable roles use the exact Keycloak group path `/tenants/{tenantId}/{role}`.
*   **User Memberships**: Users are added to one or more leaf tenant role groups.

## 2. Role-Based Access Control (RBAC)

| Role | Description |
| :--- | :--- |
| `PlatformAdmin` | **Global**: System-wide management, tenant creation, and infrastructure monitoring. |
| `TenantOwner` | **Tenant-Level**: Full control over a specific tenant, including user management. |
| `CampaignManager`| **Tenant-Level**: Permission to create, design, and launch email campaigns. |
| `TemplateDesigner`| **Tenant-Level**: Creative role focused on HTML/JSON templates and image assets. |
| `ContactManager` | **Tenant-Level**: Permission to import and manage contact lists. |
| `Analyst` | **Tenant-Level**: Read-only access to dashboards and engagement reports. |

## 3. JWT & Token Strategy
The API Gateway and Services will verify the **Bearer Token** (JWT) provided by Keycloak.

### Group Claims
The built-in Keycloak Group Membership Mapper emits full paths in a multivalued `groups`
access-token claim:
```json
{
  "groups": [
    "/tenants/tenant-guid-1/TenantOwner",
    "/tenants/tenant-guid-2/Analyst"
  ]
}
```

Only the five assignable tenant roles are parsed from paths for the active tenant.
`PlatformAdmin` remains a realm role in `realm_access.roles` and is never a tenant role.

## 4. Request Flow & Validation

1.  **Authentication**: User logs in via OpenID Connect (OIDC) and receives a JWT.
2.  **API Gateway**:
    *   Validates the JWT signature and expiration.
    *   *(Planned)* Optionally injects the `X-Tenant-Id` if only one membership exists.
3.  **Tenant Middleware**:
    *   Extracts `X-Tenant-Id` from the header.
    *   Sets the `ITenantContext` for the scope.
    *   **Note**: Membership validation is delegated to the authorization policy layer (see step 4).
4.  **Service Layer**:
    *   Uses standard .NET `[Authorize]` attributes.
    *   Custom `TenantRoleRequirement` ensures the user has the required role **for the specific tenant** being accessed.

## 5. Invitation & Onboarding Workflow

Keycloak does not provide a native "Invitation" entity. InboxHero implements this via a dedicated **`TenantManagementService`** using a "Backend-as-Proxy" pattern against the Keycloak Admin API.

### Service Boundary: TenantManagementService

`TenantManagementService` is the **sole owner** of:
- Invitation token lifecycle (creation, validation, expiry, revocation)
- Platform user provisioning in Keycloak (via Admin API — calling an external IdP is not an inter-service HTTP call)
- Tenant membership records (which platform user belongs to which tenant, with which roles)

> **Important**: This is a separate bounded context from `ContactManagementApi`.
> `ContactManagementApi` owns **marketing contacts** (email recipients).
> `TenantManagementService` owns **platform users** (people operating InboxHero).
> These must never share a database or model.

### Tenant Member Role Updates

`PUT /tenant-management/tenants/{tenantId}/members/{userId}/roles` replaces a
member's roles with one or more of the five assignable tenant roles. The backend
authorizes the caller and rejects requests whose route tenant does not match the
active tenant. It updates only the corresponding `/tenants/{tenantId}/{role}`
Keycloak group memberships; `PlatformAdmin` is a realm role and is not assignable
through this endpoint.

### Steps:
1.  **Trigger**: A `TenantOwner` sends an invitation via the UI → `TenantManagementService` API.
2.  **Creation**: `TenantManagementService` creates a "Shadow User" in Keycloak (if they don't exist) via the Admin API, set to `enabled: false`.
3.  **Token**: A unique invitation token (TTL: 72 hours) is generated and stored in `TenantManagementService`'s own database, linked to `TenantId`, `InviteeEmail`, and `Roles`.
4.  **Acceptance**: The invitee clicks the link, signs in/registers via Keycloak, and is redirected back to `TenantManagementService`'s acceptance endpoint.
5.  **Provisioning**: Upon successful return, `TenantManagementService` calls the Keycloak Admin API to:
    *   Validate the token (not expired, not already used).
    *   Enable the user.
    *   Add them to the Keycloak Group corresponding to the `TenantId`.
    *   Assign the requested Client Roles within that group.
    *   Mark the invitation token as consumed.

### Aspire Registration
`TenantManagementService` must be registered in `InboxHero.AppHost` with its own resource name in `ResourceNames.cs`. It does not publish to Kafka and does not consume any topics — it is request-driven only.

## 6. Security Invariants
*   **No Cross-Tenant Leaks**: A user with `CampaignManager` in Tenant A cannot send a campaign for Tenant B unless they also have that role in Tenant B.
*   **Privileged Rebuilds**: The `EngagementProjectionService` rebuild endpoint will require the `PlatformAdmin` role.
*   **Statelessness**: Services remain stateless regarding session data; all permissions are derived from the cryptographically signed JWT.
