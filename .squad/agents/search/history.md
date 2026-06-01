# History — Search

> Learnings and context accumulated from working on InboxHero.

*No history recorded yet. This file will be updated as the agent works on the project.*

## Learnings

### 2026-06-03: EvaluateContact gRPC uses tenant-scoped ES document id filtering

- Added `EvaluateContact` gRPC contract in SegmentationService and matching CampaignService client proto include.
- Implemented `ISegmentSearchService.MatchesContactAsync` to run a count query with segment criteria plus `_id` filter.
- Contact filtering uses `ContactSearchDocument.ComposeEsId(tenantId, contactId)` so matching is exact and tenant-safe, aligned with ContactManagement indexing behavior.
- Program wiring now maps `EvaluateContactGrpcService` in SegmentationService and registers `EvaluateContactServiceClient` in CampaignService.

### 2026-04-10: ContactSearchDocument extended with profile and custom fields

- Added `PhoneNumber`, `Company`, `JobTitle` as `text` fields with `.keyword` sub-fields — same pattern as `Email`, `FirstName`, `LastName`. This allows both full-text search and exact-match segmentation via `.keyword`.
- Added `CustomFields` as `Dictionary<string, string?>` with `= new()` default — backward compatible across all consumers (EngagementProjectionService, SegmentationService, EmailSendingService).
- ES mapping for `CustomFields` uses `.Object<Dictionary<string, string?>>(o => o.CustomFields)`. This makes individual keys queryable as `customFields.loyaltyPoints`, `customFields.tier`, etc. Dynamic mapping is enabled within the object by default.
- `ContactSearchDocument` is in `InboxHero.Shared.Contracts` — any change here touches all consuming services. New `init` properties with defaults are safe; never remove or rename existing ones.
- The `ContactManagementJsonContext` does not need manual changes — source-gen picks up new record properties automatically.
- Index mapping changes to an existing live index require a reindex or `PUT contacts/_mapping` — new fields are additive and non-breaking in ES.
- 2026-05-27: **Session 2026-05-27-contact-custom-properties — Extended search indexing:** Extended ContactSearchDocument and ContactEventIndex to support custom fields. Profile fields (PhoneNumber, Company, JobTitle) use text + keyword pattern (consistent with Email/FirstName/LastName). CustomFields stored as Object<Dictionary<string, string?>> with dynamic:true mapping to enable dot-notation queryable paths (e.g., customFields.loyaltyPoints) without query engine changes in SegmentationService. All new properties use init with defaults for backward compatibility. Index mappings are additive and non-breaking; existing consumers automatically support new fields.
