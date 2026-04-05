# Keycloak Realm Configuration

This directory contains the Keycloak realm export for InboxHero development.

## Contents

- **`realm-export.json`**: Complete realm configuration imported on first startup

## Realm: `inboxhero`

The realm is automatically imported when Keycloak starts via .NET Aspire AppHost orchestration.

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

#### `inboxhero-api` — Backend Resource Server (Bearer-Only Client)

- **Type**: Bearer-only (does not participate in login flow)
- **Flow**: None (validates tokens only)
- **Purpose**: Used by .NET services via `Keycloak.AuthServices.Authentication`

### Roles

#### Realm Roles

- **`PlatformAdmin`**: Global administrator with access to all tenants and system-wide operations. Checked via `realm_access.roles` JWT claim.
- **`default-roles-inboxhero`**: Default composite role assigned to all users.

#### Tenant-Scoped Roles (Client Roles)

Tenant-scoped roles are assigned at the **group level** (each group represents a tenant):

- `TenantOwner` — Full control over the tenant, including user management
- `CampaignManager` — Create, design, and launch campaigns
- `TemplateDesigner` — Manage HTML/JSON templates and image assets
- `Approver` — Quality control; approve campaigns before sending
- `Developer` — Manage API keys, webhooks, and integrations
- `Analyst` — Read-only access to dashboards and reports
- `ContactManager` — Import and manage contact lists

> **Note**: Tenant roles are defined but must be manually created as **client roles** in the Keycloak Admin UI or provisioned via the Keycloak Admin API by `TenantManagementService`.

### Groups (Tenants)

Each tenant is represented as a Keycloak Group. The group **ID** is the tenant GUID.

**Pre-seeded Development Tenant:**

- **ID**: `08fa3a83-ceec-411c-90f8-fff7b98f27af`
- **Name**: `08fa3a83-ceec-411c-90f8-fff7b98f27af`
- **Display Name**: `Development Tenant` (via `displayName` attribute)

Users are added to tenant groups to grant them access to that tenant. Roles are assigned at the group level.

### Client Scope: `memberships`

The `memberships` scope injects tenant membership information into the JWT.

**Expected JWT Claim Shape:**

```json
{
  "memberships": [
    { "tid": "08fa3a83-ceec-411c-90f8-fff7b98f27af", "roles": ["TenantOwner"] }
  ]
}
```

#### ⚠️ **CAVEAT: Custom Mapper Required**

Keycloak's built-in mappers **cannot produce the `{ tid, roles }[]` structure** required by InboxHero's `TenantMiddleware`.

The realm export includes:

1. **`memberships-mapper`** (Group Membership Mapper) — Maps group paths to a `groups` claim (basic fallback)
2. **`memberships-script-mapper`** (User Attribute Mapper) — Reads a `membershipRoles` user attribute containing JSON-serialized membership data

**Production Implementation Options:**

- **Option 1 (Recommended)**: Use a **JavaScript Protocol Mapper** (requires `--features=scripts` on Keycloak startup)
- **Option 2**: Store pre-computed membership JSON in user attributes and update via Keycloak Admin API
- **Option 3**: Custom Keycloak SPI extension

For implementation details, see [`docs/auth-architecture.md`](../docs/auth-architecture.md).

### Seed Users

Pre-configured users for local development:

| Username | Email | Password | Roles | Tenant Membership |
|----------|-------|----------|-------|-------------------|
| `admin` | `admin@inboxhero.local` | `Admin1234!` | `PlatformAdmin` | None (global access) |
| `owner` | `owner@inboxhero.local` | `Owner1234!` | None | `08fa3a83-ceec-411c-90f8-fff7b98f27af` (Development Tenant) with `TenantOwner` role |

**User `owner`** has a `membershipRoles` attribute containing:

```json
{
  "tid": "08fa3a83-ceec-411c-90f8-fff7b98f27af",
  "roles": ["TenantOwner"]
}
```

This is mapped to the `memberships` claim in the JWT.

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

## References

- [Keycloak Documentation](https://www.keycloak.org/documentation.html)
- [InboxHero Auth Architecture](../docs/auth-architecture.md)
- [.NET Aspire Keycloak Hosting](https://learn.microsoft.com/en-us/dotnet/aspire/authentication/keycloak-component)
