# Keycloak Admin Secrets Management with Aspire ParameterResource

When TenantManagementService needs to invite users, it must authenticate to the Keycloak Admin API using the **inboxhero-backend** client credentials. The admin client secret is now managed securely via Aspire's **ParameterResource** system.

## Quick Start

The secret is exposed as an **Aspire ParameterResource** and can be set in three ways:

### 1. **Aspire Dashboard (Recommended for Development)** ✨

When you run the Aspire AppHost, the `keycloak-admin-secret` parameter appears in the **Aspire Dashboard**:

1. **Start the AppHost:**
   ```bash
   dotnet run --project src/Aspire/InboxHero.AppHost
   ```

2. **Open Aspire Dashboard** (typically `http://localhost:18888`)

3. **Navigate to Parameters:**
   - Find the `keycloak-admin-secret` in the **Parameters** section
   - Enter: `dev-secret-inboxhero-backend`
   - The value is automatically masked (shown as •••) for security
   - Click **Save** — the TenantManagementService receives it via environment variable

4. **Persistence:**
   - The parameter is automatically saved to `.aspire/secrets.json` (git-ignored, per-machine)
   - It persists across AppHost restarts

### 2. **Environment Variables (Quick Override)**

```bash
# PowerShell
$env:ASPIRE_KEYCLOAK_ADMIN_SECRET="dev-secret-inboxhero-backend"
dotnet run --project src/Aspire/InboxHero.AppHost

# bash
export ASPIRE_KEYCLOAK_ADMIN_SECRET="dev-secret-inboxhero-backend"
dotnet run --project src/Aspire/InboxHero.AppHost

# Windows Command Prompt
set ASPIRE_KEYCLOAK_ADMIN_SECRET=dev-secret-inboxhero-backend
dotnet run --project src/Aspire/InboxHero.AppHost
```

### 3. **User Secrets (Per-Developer Local Overrides)**

For local development, store the secret per-machine (never committed to git):

```bash
cd src/Aspire/InboxHero.AppHost
dotnet user-secrets set "Parameters:keycloak-admin-secret" "dev-secret-inboxhero-backend"
```

User-secrets are stored in:
- **Windows**: `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json`
- **macOS/Linux**: `~/.microsoft/usersecrets/<UserSecretsId>/secrets.json`

---

## Development Credentials

From `keycloak/realm-export.json`:
- **Realm**: `inboxhero`
- **Admin Client ID**: `inboxhero-backend`
- **Development Secret**: `dev-secret-inboxhero-backend`

---

## Implementation Details

### How It Works

1. **AppHost registers the parameter** (`Program.cs`, lines 2-5):
   ```csharp
   var keycloakAdminSecret = builder.AddParameter(
       "keycloak-admin-secret",
       secret: true);  // Masks in logs and dashboard
   ```

2. **TenantManagementService receives the parameter** (lines ~132):
   ```csharp
   tenantManagementService
       .WithKeycloakAdminApi(keycloak, keycloakAdminSecret)
   ```

3. **Extension injects all four required environment variables**:
   ```
   KeycloakAdmin__AuthServerUrl = http://keycloak:8080  (from reference)
   KeycloakAdmin__Realm = inboxhero
   KeycloakAdmin__Resource = inboxhero-backend
   KeycloakAdmin__Credentials__Secret = {from parameter}
   ```

4. **Service startup validates** (`KeycloakAdminOptions`):
   - All four fields are required and marked with `[Required]`
   - If any are missing, startup fails with validation error

### Extension Signature

```csharp
public static IResourceBuilder<TResource> WithKeycloakAdminApi<TResource>(
    this IResourceBuilder<TResource> builder,
    IResourceBuilder<KeycloakResource> keycloak,
    IResourceBuilder<ParameterResource>? adminClientSecretParameter = null)
```

- If `adminClientSecretParameter` is provided, it's used to inject the secret
- If omitted (null), the extension falls back to the hardcoded default for backward compatibility

---

## Environment Variables Reference

The extension injects these environment variables to TenantManagementService:

| Environment Variable | Value | Source |
|---|---|---|
| `KeycloakAdmin__AuthServerUrl` | `http://keycloak:8080` | Keycloak reference |
| `KeycloakAdmin__Realm` | `inboxhero` | Hardcoded |
| `KeycloakAdmin__Resource` | `inboxhero-backend` | Hardcoded |
| `KeycloakAdmin__Credentials__Secret` | Parameter value | `keycloak-admin-secret` parameter |

---

## Production Deployments

### Azure Key Vault Integration

```csharp
var keyVault = builder.AddAzureKeyVault("keyvault");
var keycloakAdminSecret = keyVault.AddParameter("keycloak-admin-secret");

tenantManagementService
    .WithKeycloakAdminApi(keycloak, keycloakAdminSecret);
```

### GitHub Secrets (CI/CD Pipeline)

```yaml
# .github/workflows/deploy.yml
env:
  ASPIRE_KEYCLOAK_ADMIN_SECRET: ${{ secrets.KEYCLOAK_ADMIN_SECRET }}

jobs:
  deploy:
    runs-on: ubuntu-latest
    steps:
      - run: dotnet run --project src/Aspire/InboxHero.AppHost
```

### Kubernetes Secrets

```yaml
# pod spec
env:
  - name: ASPIRE_KEYCLOAK_ADMIN_SECRET
    valueFrom:
      secretKeyRef:
        name: inboxhero-secrets
        key: keycloak-admin-secret
```

---

## Troubleshooting

### 401 Unauthorized on InviteUser Endpoint

1. **Check parameter is set:**
   - Open Aspire Dashboard → **Parameters** → `keycloak-admin-secret`
   - OR verify environment variable: `echo $ASPIRE_KEYCLOAK_ADMIN_SECRET`

2. **Check service logs:**
   - TenantManagementService logs should show all four `KeycloakAdmin__*` variables
   - Look for `KeycloakAdminOptions` validation errors at startup

3. **Verify credentials:**
   - Confirm secret matches `keycloak/realm-export.json` (`dev-secret-inboxhero-backend` for dev)

### Parameter Not Appearing in Dashboard

- **Restart AppHost:** `Ctrl+C` → `dotnet run --project src/Aspire/InboxHero.AppHost`
- **Check Program.cs:** Verify lines 2-5 include parameter registration
- **Wait for dashboard refresh:** Give it 3-5 seconds to show the parameter

### Different Secrets Per Environment

Use **environment variables** for per-environment override:

```bash
# Local dev (default)
dotnet run --project src/Aspire/InboxHero.AppHost

# Staging environment
ASPIRE_KEYCLOAK_ADMIN_SECRET="staging-secret-xyz" \
  dotnet run --project src/Aspire/InboxHero.AppHost

# CI/CD (pass from GitHub Secrets)
ASPIRE_KEYCLOAK_ADMIN_SECRET="${{ secrets.STAGING_KEYCLOAK_SECRET }}" \
  dotnet run --project src/Aspire/InboxHero.AppHost
```

---

## Security Best Practices

✅ **DO:**
- Use Aspire Dashboard for local development (automatic masking and persistence)
- Use Azure Key Vault for production secrets
- Use `secret: true` on parameters to mask in logs/dashboard
- Rotate secrets regularly
- Use different secrets per environment (dev, staging, prod)
- Never commit `.aspire/secrets.json` (already in `.gitignore`)

❌ **DON'T:**
- Store production secrets in code comments or Program.cs
- Use the dev secret in production
- Share secrets via chat, email, or unencrypted channels
- Commit secrets.json files to version control
- Hardcode secrets in configuration files

---

## References

- [Aspire Parameters Documentation](https://learn.microsoft.com/en-us/dotnet/aspire/reference/aspire-parameters)
- [Azure Key Vault with Aspire](https://learn.microsoft.com/en-us/dotnet/aspire/reference/aspire-integrations#azure)
- [dotnet user-secrets](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-user-secrets)
- [GitHub Secrets in Actions](https://docs.github.com/en/actions/security-guides/using-secrets-in-github-actions)
