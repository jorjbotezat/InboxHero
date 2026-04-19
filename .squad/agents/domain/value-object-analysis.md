# Value Object Opportunity Analysis — InboxHero
*Produced by Domain Modeling Agent, 2025-04-19*

## Decision Framework

### ✅ RECOMMEND as value object when ALL of these are true:
1. The concept has **validation rules** (format, range, allowed values) — e.g., email must match RFC, percentage must be 0-100
2. The concept has **business meaning beyond its primitive** — "Email" is not just a string, it's a communication channel
3. The concept appears in **2+ places** (if it appears once, a local guard clause may suffice)
4. Extracting it would **eliminate duplicated validation logic** across handlers/endpoints

### ❌ DO NOT recommend as value object when ANY of these are true:
- It's a simple scalar with no rules (e.g., `Name string` where any non-empty string is valid)
- The validation is trivial (`ArgumentException.ThrowIfNullOrWhiteSpace`) and appears once
- It would just be a wrapper with no additional behavior or validation
- It's an infrastructure concept (IDs used as FK references, blob paths, Kafka topics)

### 🤔 Gray area — use judgment:
- Concepts that appear once but have complex validation
- Concepts shared across services (shared value objects belong in Shared.Kernel)
- Status/state types — often better as enums than value objects

---

## Service Analysis

### ContactManagementApi
**Existing value objects:** 
- ✅ `EmailAddress` — extends `ValueObject`, validates email format using `MailAddress`, normalizes to lowercase

**Candidates found:**

| Property | Current Type | On Entity | Recommendation | Reason |
|----------|-------------|-----------|----------------|--------|
| Email | string | Contact | ✅ Already done — EmailAddress VO | — |
| FirstName | string | Contact | ❌ Skip | Any non-empty string is valid — no business rules to encode. Nullable by design. |
| LastName | string | Contact | ❌ Skip | Any non-empty string is valid — no business rules to encode. Nullable by design. |

**Analysis:** ContactManagementApi is exemplary. The `EmailAddress` value object is the only one needed here. Names are intentionally flexible with no format constraints.

---

### SegmentationService
**Existing value objects:** 
- None (but `Criteria` is a candidate)

**Candidates found:**

| Property | Current Type | On Entity | Recommendation | Reason |
|----------|-------------|-----------|----------------|--------|
| Name | string | Segment | ❌ Skip | Simple non-empty validation. Guard clause in domain method is sufficient. |
| Criteria | Criteria class | Segment | ⚠️ **Refactor (not extract)** | Already a domain concept, but it's a mutable class with `init` properties. Should be converted to `readonly record struct` for value semantics OR made immutable by design. Not a new value object, but needs immutability. See audit plan Priority 2. |
| ContactCount | long | Segment | ❌ Skip | Just a non-negative integer. No complex validation rules. The business logic (must be >= 0) is trivial and encapsulated in `SetContactCount()`. |
| Field | string | Criteria | ❌ Skip | Field names are variable (contact properties). No validation rules beyond non-empty for leaf nodes. |
| Value | string | Criteria | ❌ Skip | Values are heterogeneous (strings, numbers). Validation is context-dependent (handled by `ValidCriteriaAttribute`). |

**Analysis:** SegmentationService has `Criteria` as a domain concept, but it's not a value object in the traditional sense — it's a composite/tree structure representing query criteria. Making it immutable is the right fix, not extracting it as a new VO.

---

### EmailTemplateService
**Existing value objects:** 
- None

**Candidates found:**

| Property | Current Type | On Entity | Recommendation | Reason |
|----------|-------------|-----------|----------------|--------|
| Name | string | EmailTemplate | ❌ Skip | Simple non-empty validation. Encapsulated in private `SetName()` method. No complex rules. |
| Description | string | EmailTemplate | ❌ Skip | Nullable, any string is valid. No validation rules. |
| Subject | string | EmailTemplate | ❌ Skip | Nullable, any string is valid (max length constraint is infrastructure-level, not domain-level). No format rules. |
| HtmlBlobPath | string | EmailTemplate | ❌ Skip | Infrastructure concern — blob storage path. Built from tenant + template IDs. Not a domain concept. |
| DesignJsonBlobPath | string | EmailTemplate | ❌ Skip | Infrastructure concern — blob storage path. Not a domain concept. |

**Analysis:** EmailTemplateService has simple strings with no complex business rules. The blob paths are infrastructure paths built from IDs — they don't represent domain concepts that need encapsulation.

---

### CampaignService
**Existing value objects:** 
- None

**Candidates found:**

| Property | Current Type | On Entity | Recommendation | Reason |
|----------|-------------|-----------|----------------|--------|
| Name | string | Campaign | ❌ Skip | Simple non-empty validation. No format rules. Guard clause is sufficient. |
| FromName | string | Campaign | ⚠️ **Consider combining** | See "FromEmailAddress" recommendation below. |
| FromEmail | string | Campaign | ✅ **Tier 1 — FromEmailAddress** | Email validation appears in endpoint as `[EmailAddress]` attribute. Should reuse or create value object. See cross-service analysis. |
| Subject | string | Campaign | ❌ Skip | Nullable, any string is valid (max length is DB constraint, not domain rule). No format rules. |
| TotalRecipients | int | Campaign | ❌ Skip | Just a non-negative integer. No complex validation. Managed via domain method `SetStats()`. |
| EmailsSent | int | Campaign | ❌ Skip | Just a non-negative integer. No complex validation. |
| EmailsFailed | int | Campaign | ❌ Skip | Just a non-negative integer. No complex validation. |
| Cache keys | string | Campaign | ❌ Skip | Infrastructure concern — Redis cache keys. Should be moved out of domain entirely (see audit plan Priority 2). |

**Analysis:** Campaign needs email address validation for `FromEmail`. The existing `EmailAddress` VO from ContactManagementApi could be reused, OR we create a `FromEmailAddress` value object that encodes the "sender" email concept (which may have different validation rules than contact emails in the future).

---

### AnalyticsService
**Existing value objects:** 
- None

**Candidates found:**

| Property | Current Type | On Entity | Recommendation | Reason |
|----------|-------------|-----------|----------------|--------|
| OriginalUrl | string | CampaignLink | ✅ **Tier 2 — HttpUrl** | URL validation (not just non-empty). Could prevent invalid URLs from being stored. This is a proper domain concept. See cross-service analysis. |
| Position | int | CampaignLink | ❌ Skip | Just an integer. No validation rules (any int is valid for position). |
| FromEmail | string | CampaignSnapshot | ✅ **Tier 1 — FromEmailAddress** | Same as CampaignService — should reuse shared value object. See cross-service analysis. |
| FromName | string | CampaignSnapshot | ⚠️ **Consider combining** | See "FromEmailAddress" recommendation. |
| Subject | string | CampaignSnapshot | ❌ Skip | Read model — no domain validation. |
| SegmentCriteriaJson | string | CampaignSnapshot | ❌ Skip | Serialized JSON — infrastructure concern, not a domain concept. |
| HtmlTemplate | string | CampaignSnapshot | ❌ Skip | Read model — raw HTML storage, not a domain concept. |
| ContactContent | string | CampaignRecipient | ❌ Skip | Serialized JSON — infrastructure concern. |
| All properties | — | AnalyticsEvent | ❌ Skip | Anemic read model with public setters — NOT a domain entity. See audit plan Priority 1. |

**Analysis:** AnalyticsService has mixed domain/read-model entities. `CampaignLink` is a proper entity and could benefit from `HttpUrl` value object for URL validation. The snapshot/recipient entities are read models and should not have value objects (they're infrastructure projections).

---

### TenantManagementService
**Existing value objects:** 
- None

**Candidates found:**

| Property | Current Type | On Entity | Recommendation | Reason |
|----------|-------------|-----------|----------------|--------|
| Name | string | Tenant | ❌ Skip | Simple non-empty validation. Guard clause in factory method is sufficient. |
| UserId | string | TenantMembership | ❌ Skip | Keycloak sub claim (external ID). No validation rules beyond non-empty. Not our domain concept. |
| UserEmail | string | TenantMembership | ✅ **Tier 1 — EmailAddress** | Email validation. Should reuse shared `EmailAddress` VO. See cross-service analysis. |
| Roles | string[] | TenantMembership | ❌ Skip | Array of role names. No complex validation (Keycloak manages valid roles). |
| InviteeEmail | string | Invitation | ✅ **Tier 1 — EmailAddress** | Email validation (endpoint uses `[EmailAddress]` attribute). Should reuse shared VO. |
| Token | string | Invitation | ❌ Skip | SHA256 hash (infrastructure). Not a domain concept. |

**Analysis:** TenantManagementService needs email validation in two places (`UserEmail`, `InviteeEmail`). Both should use the shared `EmailAddress` value object.

---

### EmailSendingService
**Existing value objects:** 
- None (no domain layer by design)

**Candidates found:**

| Property | Current Type | On Entity | Recommendation | Reason |
|----------|-------------|-----------|----------------|--------|
| FromEmail | string | SendEmail message | ✅ **Tier 1 — FromEmailAddress** | Email validation. Should reuse shared value object. |
| FromName | string | SendEmail message | ⚠️ **Consider combining** | See "FromEmailAddress" recommendation. |
| Subject | string | SendEmail message | ❌ Skip | Actor message DTO — no domain validation needed. |
| All properties | — | Actor messages | ❌ Skip | These are Akka.NET messages (DTOs), not domain entities. EmailSendingService has no domain layer. |

**Analysis:** EmailSendingService is actor-based orchestration with no domain layer. If we extract `FromEmailAddress` as a shared value object, it could be used here for consistency, but it's not critical (these are DTOs, not domain entities).

---

## Cross-Service / Shared Value Objects

Value objects that appear in 2+ services and should live in `InboxHero.Shared.Kernel`:

| Concept | Services | Current State | Recommendation |
|---------|----------|---------------|----------------|
| **EmailAddress** | ContactManagement (Contact.Email), TenantManagement (Invitation.InviteeEmail, TenantMembership.UserEmail) | Defined in ContactManagementApi Domain | ✅ **Move to Shared.Kernel** — This is a cross-cutting domain concept. Reuse for all email validation. |
| **FromEmailAddress** | CampaignService (Campaign.FromEmail + FromName), AnalyticsService (CampaignSnapshot.FromEmail + FromName), EmailSendingService (SendEmail.FromEmail + FromName) | Validated via `[EmailAddress]` attribute at endpoint level | ✅ **Create in Shared.Kernel** — Encodes "sender email" concept. Could combine FromEmail + FromName into a single value object with validation. Alternative: reuse `EmailAddress` for FromEmail only. |
| **HttpUrl** | AnalyticsService (CampaignLink.OriginalUrl), potentially others | Plain string with `.Trim()` validation | ⚠️ **Consider creating** — URL validation (format, scheme). Medium priority. |

---

## Recommended New Value Objects — Prioritized

### Tier 1 — High Impact (encode important business rules, prevent bugs)

#### 1. `EmailAddress` → Move to Shared.Kernel
- **Current location:** `InboxHero.ContactManagementApi/Domain/ContactAggregate/EmailAddress.cs`
- **Target location:** `InboxHero.Shared.Kernel/ValueObjects/EmailAddress.cs`
- **Services using it:** ContactManagement, TenantManagement, potentially CampaignService
- **Implementation:** Already implemented as `ValueObject` subclass — just move it
- **Validation rules:** 
  - Cannot be null/empty
  - Must match RFC email format (via `MailAddress`)
  - Normalized to lowercase for consistency
- **Impact:** Eliminates `[EmailAddress]` attribute validation scattered across endpoints, centralizes email validation logic

#### 2. `FromEmailAddress` → Create in Shared.Kernel
- **Services using it:** CampaignService, AnalyticsService, EmailSendingService
- **Current state:** Validated via `[EmailAddress]` attribute in endpoints
- **Two design options:**

**Option A: Single value object for email only**
```csharp
// Reuse existing EmailAddress for FromEmail field
public string FromEmail { get; private set; } // becomes EmailAddress
public string FromName { get; private set; } // stays string
```

**Option B: Composite value object for email + name**
```csharp
public sealed class FromEmailAddress : ValueObject
{
    public string Name { get; }
    public EmailAddress Email { get; } // or string
    
    public FromEmailAddress(string name, string email)
    {
        Name = !string.IsNullOrWhiteSpace(name) ? name.Trim() : throw new ArgumentException(...);
        Email = new EmailAddress(email); // validates email format
    }
    
    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Name;
        yield return Email;
    }
}

// Usage in Campaign:
public FromEmailAddress FromAddress { get; private set; }
```

**Recommendation:** **Option B (composite)** — FromEmail and FromName are always used together as a pair in campaigns. Encapsulating them together ensures consistency. However, this is a **judgment call** — Option A (reuse `EmailAddress` for FromEmail only) is simpler and equally valid.

**Validation rules:**
- Name: non-empty, max length (200 chars)
- Email: RFC email format validation (reuse `EmailAddress` VO)

**Impact:** Centralizes "sender" validation across campaign creation and email sending. Prevents invalid sender addresses from being stored.

---

### Tier 2 — Nice to Have (improve expressiveness, minor validation)

#### 3. `HttpUrl` → Create in Shared.Kernel
- **Services using it:** AnalyticsService (CampaignLink.OriginalUrl)
- **Current state:** Simple `.Trim()` and non-empty validation
- **Implementation:** `readonly record struct` for performance
- **Validation rules:**
  - Cannot be null/empty
  - Must be valid URL format (use `Uri.TryCreate()`)
  - Must have http/https scheme (or allow others?)
  - Normalize trailing slashes for consistency (optional)

```csharp
public readonly record struct HttpUrl
{
    public string Value { get; }
    
    public HttpUrl(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("URL cannot be null or empty.", nameof(value));
        
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            throw new ArgumentException("Invalid URL format.", nameof(value));
        
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("URL must use HTTP or HTTPS scheme.", nameof(value));
        
        Value = value.Trim();
    }
    
    public override string ToString() => Value;
}
```

**Impact:** Prevents invalid URLs from being stored in `CampaignLink`. Medium benefit — URL validation is currently only done via `.Trim()`.

---

### Tier 3 — Skip (over-engineering or insufficient justification)

#### Why NOT to create these value objects:

| Concept | Why Skip |
|---------|----------|
| **Name** (Segment, Campaign, EmailTemplate, Tenant) | No business rules beyond non-empty. Names are intentionally flexible. Guard clauses are sufficient. Creating a `Name` VO would add ceremony without benefit. |
| **Subject** (Campaign, EmailTemplate) | Nullable, any string is valid. Max length is a database constraint, not a domain rule. No format rules. |
| **FirstName / LastName** (Contact) | Nullable, any string is valid. Names are intentionally flexible with no format constraints. |
| **ContactCount / TotalRecipients** | Just non-negative integers. No complex validation. The business logic (>= 0) is trivial and encapsulated in domain methods. |
| **Position** (CampaignLink) | Just an integer. No validation rules. Any int is valid for position. |
| **BlobPath** (EmailTemplate) | Infrastructure concern — storage paths built from IDs. Not a domain concept. |
| **Cache keys** (Campaign) | Infrastructure concern — Redis cache keys. Should be moved out of domain entirely. |
| **Token** (Invitation) | SHA256 hash — infrastructure concern. Not a domain concept. |
| **Criteria** (Segment) | Already a domain concept, but it's a composite tree structure, not a simple value object. Needs refactoring to be immutable, not extraction as a new VO. |

---

## Implementation Notes

### Sequencing

1. **Phase 1 — Move EmailAddress to Shared.Kernel**
   - Move `EmailAddress.cs` from ContactManagementApi to Shared.Kernel
   - Update namespace: `InboxHero.Shared.Kernel.ValueObjects`
   - Update ContactManagementApi to reference shared VO
   - Replace `[EmailAddress]` attributes in TenantManagement endpoints with domain validation via `EmailAddress` VO

2. **Phase 2 — Create FromEmailAddress (if Option B chosen)**
   - Create `FromEmailAddress` composite VO in Shared.Kernel
   - Refactor `Campaign` to use `FromEmailAddress` instead of `FromEmail + FromName` strings
   - Update CampaignService handlers and endpoints
   - Update AnalyticsService `CampaignSnapshot` projection (read model — may keep as strings)
   - Update EmailSendingService actor messages (DTOs — may keep as strings)

3. **Phase 3 — Create HttpUrl (optional)**
   - Create `HttpUrl` readonly record struct in Shared.Kernel
   - Refactor `CampaignLink.OriginalUrl` to use `HttpUrl`
   - Update AnalyticsService handlers

### Value Object Pattern Choice

- **EmailAddress:** Already implemented as `ValueObject` subclass — keep it
- **FromEmailAddress:** If composite (Option B), extend `ValueObject` for multi-property equality
- **HttpUrl:** Use `readonly record struct` for performance (no heap allocation)

### JSON Serialization

All shared value objects in Shared.Kernel must be registered in `SharedContractsJsonContext` for System.Text.Json source generation. Use `ValueObjectJsonConverterFactory` (already exists) for automatic value object serialization.

### EF Core Mapping

Value objects need explicit EF Core configuration:

```csharp
// Example for EmailAddress
builder.Property(e => e.Email)
    .HasConversion(
        v => v.Value,
        v => new EmailAddress(v))
    .HasMaxLength(200);

// Example for FromEmailAddress (composite)
builder.OwnsOne(e => e.FromAddress, nav =>
{
    nav.Property(f => f.Name).HasColumnName("FromName").HasMaxLength(200);
    nav.Property(f => f.Email).HasConversion(
        v => v.Value,
        v => new EmailAddress(v)).HasColumnName("FromEmail").HasMaxLength(200);
});
```

---

## Rejected Alternatives & Trade-offs

### Why NOT use readonly record struct everywhere?

`readonly record struct` is more performant (no heap allocation), but:
- Cannot inherit from `ValueObject` base class (structs can't inherit from classes)
- Must manually implement equality for multi-property value objects
- Less discoverability (doesn't appear in inheritance hierarchy)

**Decision:** Use `ValueObject` subclass for multi-property value objects (EmailAddress, FromEmailAddress), use `readonly record struct` for simple wrappers (HttpUrl). Both patterns are valid DDD.

### Why NOT extract validation into attributes?

We could keep using `[EmailAddress]` and other validation attributes instead of value objects. However:
- ❌ Validation attributes are application-layer concerns, not domain
- ❌ Domain entities can be constructed in invalid states if attributes are bypassed
- ❌ Validation logic is scattered across endpoints instead of centralized in domain
- ✅ Value objects enforce invariants at construction time — invalid state is impossible

### Why NOT create a generic `NonEmptyString` value object?

We could create a `NonEmptyString` VO for Name, Subject, etc. However:
- ❌ Over-engineering — `ArgumentException.ThrowIfNullOrWhiteSpace` is sufficient
- ❌ No business rules beyond non-empty (no format, range, or semantic validation)
- ❌ Would be used everywhere, adding ceremony without clear benefit
- ✅ Simple guard clauses in domain constructors/methods are more readable

---

## Summary

**Recommended changes:**

1. ✅ **Move `EmailAddress` to Shared.Kernel** (Tier 1) — High impact, eliminates duplicated validation
2. ✅ **Create `FromEmailAddress` composite VO in Shared.Kernel** (Tier 1) — Encodes sender concept, prevents invalid sender addresses
3. ⚠️ **Consider creating `HttpUrl` in Shared.Kernel** (Tier 2) — Improves URL validation, medium benefit

**Total new/moved value objects:** 2-3 (depending on HttpUrl decision)

**Services affected:**
- ContactManagementApi: Uses moved `EmailAddress`
- TenantManagementService: Uses moved `EmailAddress`
- CampaignService: Uses new `FromEmailAddress` (or reuses `EmailAddress`)
- AnalyticsService: Uses `FromEmailAddress` (read model), optionally `HttpUrl`
- EmailSendingService: May use `FromEmailAddress` for consistency (DTOs)

**Key insight:** InboxHero has intentionally simple, flexible domain models with minimal validation rules. Most properties are basic strings or integers with no format constraints. Only email addresses and potentially URLs warrant value object extraction. Over-extracting value objects (e.g., for every string property) would add complexity without benefit.
