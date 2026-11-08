# Keycloak Realm Configuration

This directory contains the Keycloak realm export for InboxHero development.

## Contents

- **`realm-export.json`**: Complete realm configuration imported on first startup *(added in PR #37)*
- **`themes/inboxhero/`**: Custom Keycloak login theme matching InboxHero's dark/teal UI branding

## Realm: `inboxhero`

The realm is automatically imported when Keycloak starts via .NET Aspire AppHost orchestration.

> The import runs only when Keycloak initializes a new data volume. Existing persistent
> realms are not updated from `realm-export.json`.

### Configuration Summary

| Setting | Value |
|---------|-------|
| Realm Name | `inboxhero` |
| Authority URL | `http://localhost:18080/realms/inboxhero` |
| JWKS Endpoint | `http://localhost:18080/realms/inboxhero/protocol/openid-connect/certs` |
| Access Token Lifespan | 5 minutes (300 seconds) |
| SSO Session Idle Timeout | 30 minutes (1800 seconds) |
| SSO Session Max Lifespan | 10 hours (36000 seconds) |

### Clients

#### `inboxhero-web` — Angular SPA (Public OIDC Client)

- **Type**: Public client with PKCE (S256)
- **Flow**: Authorization Code Flow only (no implicit or direct access grants)
- **Redirect URIs**: `http://localhost:4200/*`
- **Web Origins**: `http://localhost:4200`
- **Default Scopes**: `openid`, `profile`, `email`, `roles`, `memberships`

#### `inboxhero-api` — Backend Resource Server

- **Type**: Resource Server client — no standard flow, no direct access grants, no service accounts (validates tokens only)
- **Flow**: None (token validation only via JWKS)
- **Purpose**: Used by .NET services via `Keycloak.AuthServices.Authentication`

### Roles

#### Realm Roles

- **`PlatformAdmin`**: Global administrator with access to all tenants and system-wide operations. Checked via `realm_access.roles` JWT claim.
- **`default-roles-inboxhero`**: Default composite role assigned to all users.

#### Tenant-Scoped Roles

Tenant-scoped roles are represented by the final segment of a tenant role group:

- `TenantOwner` — Full control over the tenant, including user management
- `CampaignManager` — Create, design, and launch campaigns
- `TemplateDesigner` — Manage HTML/JSON templates and image assets
- `ContactManager` — Import and manage contact lists
- `Analyst` — Read-only access to dashboards and reports

### Groups (Tenants)

Tenant roles use the exact hierarchical group path `/tenants/{tenantId}/{role}`. Add a
user to one or more leaf role groups; do not use user attributes for tenant roles.

**On-Demand Development Tenant Seeding:**

No tenant is pre-seeded on startup. Use the **"Seed Demo Tenant"** command button on `inboxhero-tenantmanagementservice` in the .NET Aspire Dashboard to dynamically create a new `tenantId`, provision `/tenants/{tenantId}/{role}` groups in Keycloak, assign `owner@inboxhero.local` to `/tenants/{tenantId}/TenantOwner`, and seed custom fields, 300 contacts, and segments.

The built-in Keycloak Group Membership Mapper emits these full paths as a multivalued
`groups` access-token claim.

### Client Scope: `memberships`

The `memberships` scope injects full tenant role group paths into the `groups` JWT claim.

**Expected JWT Claim Shape:**

```json
{
  "groups": [
    "/tenants/{tenantId}/TenantOwner"
  ]
}
```

The realm export uses only Keycloak's built-in Group Membership Mapper with
`full.path=true` and `multivalued=true`; no custom user-attribute mapper is used.

### Migrating Persistent Realms

Before deploying this group-based authorization model to an existing realm, create the
`/tenants/{tenantId}/{role}` hierarchy, move every user to its appropriate leaf role
groups, and configure the Group Membership Mapper to emit full paths into the `groups`
access-token claim. The services temporarily accept the prior `memberships` claim only
when no valid group role path is present; valid group claims are authoritative and are
never combined with legacy roles.

For local development, either perform that migration in the Keycloak Admin UI or stop
Aspire and remove the specific persistent Keycloak volume before restarting. Do not
remove shared Docker volumes.

### Keycloak Admin Client Secret

The AppHost requires the `keycloak-admin-client-secret` secret parameter for
Tenant Management. Configure it outside source control, for example with:

```bash
dotnet user-secrets set "Parameters:keycloak-admin-client-secret" "<secret>" \
  --project src/Aspire/InboxHero.AppHost
```

Use a deployment secret provider for non-development environments and rotate the
Keycloak client secret independently of application configuration.

### Seed Users

Pre-configured users for local development:

| Username | Email | Password | Roles | Tenant Membership |
|----------|-------|----------|-------|-------------------|
| `admin` | `admin@inboxhero.local` | `Admin1234!` | `PlatformAdmin` | None (global access) |
| `owner` | `owner@inboxhero.local` | `Owner1234!` | None | Assigned on-demand via Aspire **Seed Demo Tenant** button |

> ⚠️ **Security Note**: These are **development credentials only**. Never use these passwords in production.

### Re-Exporting the Realm

If you make changes to the realm via the Keycloak Admin UI and want to update the export:

#### Option 1: Export via Admin UI

1. Navigate to `http://localhost:18080/admin` and sign in
2. Select the `inboxhero` realm
3. Click **Realm settings** → **Action** → **Partial export**
4. Select **Export groups and roles**, **Export clients**
5. Download the JSON file and replace `realm-export.json`

#### Option 2: Export via CLI (inside the Keycloak container)

```bash
docker exec -it <keycloak-container-name> /opt/keycloak/bin/kc.sh export \
  --dir /tmp/export \
  --realm inboxhero \
  --users realm_file

docker cp <keycloak-container-name>:/tmp/export/inboxhero-realm.json ./keycloak/realm-export.json
```

### Keycloak Admin UI

- **URL**: `http://localhost:18080/admin`
- **Default Credentials** (if not using realm import):
  - Username: `admin`
  - Password: `admin` (or set via `KEYCLOAK_ADMIN_PASSWORD` env var)

## Custom Login Theme (`inboxhero`)

InboxHero includes a customized Keycloak login theme matching the Angular Web application's teal brand palette (`#14b8a6`, `#0f766e`, `#1f2937`).

### Structure

```
keycloak/themes/inboxhero/login/
├── theme.properties           # Theme config (inherits from keycloak, locales=en)
├── messages/
│   └── messages_en.properties # English localized texts (titles, buttons)
└── resources/
    ├── css/
    │   └── login.css          # Customized gradients, card, inputs, buttons
    └── img/
        ├── logo.svg           # Vector mail brand logo
        └── logo.png           # InboxHero logo
```

### Aspire Orchestration Mount

The theme is mounted into the Keycloak container in `InboxHero.AppHost/Program.cs`:

```csharp
var keycloak = builder.AddKeycloak(ResourceNames.Keycloak, port: 18080)
    .WithLifetime(ContainerLifetime.Persistent)
    .WithRealmImport("../../../keycloak")
    .WithBindMount("../../../keycloak/themes", "/opt/keycloak/themes");
```

### Applying the Theme

The `realm-export.json` specifies `"loginTheme": "inboxhero"`. If running against an existing persistent container volume where the realm has already been initialized, either:
1. In Keycloak Admin UI (`http://localhost:18080/admin`), go to **Realm Settings** → **Themes** → set **Login theme** to `inboxhero` and save.
2. Or remove the persistent Keycloak container/volume so the realm re-imports on start.

## References

- [Keycloak Documentation](https://www.keycloak.org/documentation.html)
- [InboxHero Auth Architecture](../docs/auth-architecture.md)
- [.NET Aspire Keycloak Hosting](https://learn.microsoft.com/en-us/dotnet/aspire/authentication/keycloak-component)
