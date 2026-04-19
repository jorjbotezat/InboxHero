# History — Domain

> Learnings and context accumulated from working on InboxHero.

## Learnings

- 2026-04-19: `AuditableEntity.Version` is a `Guid` (not `byte[]` rowversion). It is a manually-managed optimistic concurrency token, not a SQL Server auto-increment `rowversion`. EF Core config uses `.IsConcurrencyToken()`, not `.IsRowVersion()`.
- 2026-04-19: The `Tenant` aggregate owns its `TenantMembership` children. Memberships must be added via `Tenant.AddMembership()` — never by inserting directly into `db.TenantMemberships`. The `_memberships` backing field is `private` and EF Core must be configured with `.HasField("_memberships").UsePropertyAccessMode(PropertyAccessMode.Field)`.
- 2026-04-19: `Tenant.TenantId` (inherited from `Entity`) is self-referential on the `Tenants` table and must be ignored in EF Core config: `t.Ignore(x => x.TenantId)`.
- 2026-04-19: `Tenant` is an `AuditableEntity` and `IAggregateRoot`. It was added in the TenantManagementService to give tenants a proper identity and name, separate from Keycloak group management.
