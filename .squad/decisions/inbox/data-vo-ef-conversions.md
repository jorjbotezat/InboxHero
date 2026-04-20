### 2026-04-20 08:28: EF Core value converter configs for domain VOs

**By:** Data  
**What:** Added `HasConversion()` configurations for `EmailAddress` and `HttpUrl` value objects introduced by Domain  
**Migrations created:**
- `TenantManagementService`: `20260419204907_DomainValueObjects` (no schema changes)
- `AnalyticsService`: `20260420062746_DomainValueObjects` (no schema changes)

**Schema changes:** None. Value converters store VOs as strings with the same column name and type as before. The conversions are transparent to the database schema.

**Pattern:** `HasConversion(v => v.Value, v => new VO(v))` for single-property value objects

**Constructor Binding Fix:**  
`CampaignLink` had a constructor expecting `string originalUrl` but property was `HttpUrl OriginalUrl`. EF Core couldn't bind the constructor parameter. Fixed by adding a private parameterless constructor to `CampaignLink` for EF materialization (standard pattern for entities with constructors).

**Entity Type Configuration Styles:**
- `TenantManagementService`: Inline configuration in `DbContext.OnModelCreating()`
- `AnalyticsService`: Separate `IEntityTypeConfiguration<T>` files per entity
- Both patterns work; AnalyticsService pattern is more modular for complex configurations
