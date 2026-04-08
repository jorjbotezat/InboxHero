# Keycloak Realm Configuration

This directory contains the Keycloak realm export used by the Aspire AppHost to bootstrap the `inboxhero` realm during local development.

## How It's Used

The AppHost mounts this directory via `.WithRealmImport("../../../keycloak")`. On first startup, Keycloak imports `realm-export.json` to create the realm, clients, roles, and scopes automatically.

## ⚠️ Dev-Only Credentials

**All credentials in `realm-export.json` are development placeholders. They MUST NOT be used in staging or production.**

| Credential | Value | Purpose |
|---|---|---|
| `inboxhero-backend` client secret | `dev-secret-do-not-use-in-production` | Backend service-to-service auth (M2M) |

The `inboxhero-backend` client secret is a well-known dev placeholder. In production, replace it with a secrets-manager-injected value (e.g., Azure Key Vault, GitHub Actions secret) and never commit the real value to source control.

## Updating the Realm

If you make changes to the realm via the Keycloak Admin UI (clients, roles, scopes, flows), export the realm again and replace `realm-export.json`:

```bash
# From inside the running Keycloak container
/opt/keycloak/bin/kc.sh export --dir /tmp/export --realm inboxhero
```

Then copy `/tmp/export/inboxhero-realm.json` here, rename it to `realm-export.json`, and commit.
