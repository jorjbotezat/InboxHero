# History — Data

> Learnings and context accumulated from working on InboxHero.

## Learnings

### EF Core Value Object Conversions (2025-04-20)

**Services and Patterns:**
- **TenantManagementService** (SQL Server): Uses inline entity configuration in `TenantManagementDbContext.OnModelCreating()` rather than separate `IEntityTypeConfiguration<T>` files
- **AnalyticsService** (PostgreSQL): Uses separate `IEntityTypeConfiguration<T>` files per entity in `Infrastructure/DbContexts/`

**Value Converter Pattern for Single-Property Value Objects:**
```csharp
builder.Property(e => e.EmailAddress)
    .HasConversion(
        v => v.Value,           // to database: extract string
        v => new EmailAddress(v)) // from database: construct VO
    .HasColumnName("EmailAddress")
    .IsRequired()
    .HasMaxLength(200);
```

**Constructor Binding with Value Objects:**
When an entity has a constructor that takes a `string` parameter but the property is a value object (e.g., `HttpUrl`), EF Core cannot bind the constructor parameter. Solutions:
1. Add a `private` parameterless constructor (preferred for EF materialization)
2. Use shadow properties (complex, not recommended)
3. Configure custom factory (overkill for simple cases)

**Migration Outcomes:**
- `TenantManagementService`: `20260419204907_DomainValueObjects` — no schema changes (value converters transparent)
- `AnalyticsService`: `20260420062746_DomainValueObjects` — no schema changes (value converters transparent)
- Value converters that store the same column type (string → string) don't generate schema migrations

**Namespace Changes:**
- AnalyticsService moved `AnalyticsEvent`, `CampaignSnapshot`, `CampaignRecipient` from `Domain/` to `Infrastructure/ReadModels/`
- GlobalUsings.cs already included the new namespace, so entity configurations didn't need updates

**2026-04-20 (team update):** Domain audit decisions merged into `.squad/decisions.md`. All three migration outcomes documented. Backend and Domain agents completed integration work. All decisions documented: domain-audit-findings, domain-audit-implementation, domain-value-objects, backend-tenant-aggregate-boundary, backend-vo-handler-updates, data-vo-ef-conversions. PR squad/domain-analysis ready for review.
