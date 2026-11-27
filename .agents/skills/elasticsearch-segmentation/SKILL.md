---
name: elasticsearch-segmentation
description: >-
  Guides Elasticsearch indexing, engagement projection, and dynamic segment query building
  across InboxHero (`InboxHero.ContactManagementApi`, `InboxHero.EngagementProjectionService`,
  and `InboxHero.SegmentationService`). Covers current index names, `ContactSearchDocument`,
  `CampaignEngagementDocument`, per-link keys, `ElasticQueryFactory`, and
  `ICriteriaQueryStrategy` implementations. Use whenever modifying ES indices, mappings,
  engagement projections, or segmentation criteria.
---

# InboxHero Elasticsearch & Segmentation Architecture

Follow these patterns whenever working on Elasticsearch indices, contact/engagement projections, or segmentation query strategies.

## 1. Current Elasticsearch Indices (`ResourceNames.ElasticsearchIndex`)

All index names and templates are centralized in `src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs`:

| Constant / Helper | Index / Pattern | Managed By | Definition Type |
| --- | --- | --- | --- |
| `GetTenantContactsIndex(Guid tenantId)` | `contacts-{tenantId:N}` (template `contacts-template`, pattern `contacts-*`) | `InboxHero.ContactManagementApi` | `IEventIndexTemplate` (`ContactEventIndex`) |
| `CampaignEngagements` | `campaign-engagements` | `InboxHero.EngagementProjectionService` | `IEventIndex` (`CampaignEngagementIndex`) |
| `ContactCampaignInteractions` | `contact-campaign-interactions` | `InboxHero.EngagementProjectionService` | `IEventIndex` (`ContactCampaignInteractionIndex`) |
| `ContactLinkClicks` | `contact-link-clicks` | `InboxHero.EngagementProjectionService` | `IEventIndex` (`ContactLinkClickIndex`) |

Indices and index templates are registered via `AddElasticsearchIndexes(typeof(IMarker))` and ensured at startup with `await app.EnsureElasticsearchIndexesAsync()`.

---

## 2. Document Models & Key Formats

### `ContactSearchDocument` (`src/Shared/InboxHero.Shared.Contracts/Contacts/ContactSearchDocument.cs`)

Stored in per-tenant indices `contacts-{tenantId:N}` with document ID `{tenantId:N}:{id:N}` via `ContactSearchDocument.ComposeEsId(tenantId, id)`.

- **Core properties**: `TenantId` (`keyword`), `Id` (`keyword`), `Email`, `FirstName`, `LastName`, `PhoneNumber`, `Company`, `JobTitle` (`text` + `.keyword` sub-field), `CreatedAt` (`date`), `LastModifiedAt` (`date`).
- **Dynamic custom fields (`CustomFields` / `ContactCustomFieldsDocument`)** mapped via dynamic templates in `ContactEventIndex`:
  - `customFields.string.*` → `text` + `.keyword`
  - `customFields.number.*` → `double`
  - `customFields.date.*` → `date`
  - `customFields.boolean.*` → `boolean`

### `CampaignEngagementDocument` (`src/Services/InboxHero.EngagementProjectionService/Domain/CampaignEngagementDocument.cs`)

Stored in `campaign-engagements` with four `keyword` arrays:

```csharp
public sealed record CampaignEngagementDocument(
    string[] SentIds,
    string[] FailedIds,
    string[] OpenerIds,
    string[] ClickerIds);
```

- **Campaign-level document ID**: `{campaignId:N}` — holds `sentIds`, `failedIds`, `openerIds`, and `clickerIds` (each element is `contactId.ToString("D")`).
- **Per-link click document ID**: `{campaignId:N}:{linkId:N}` — holds `clickerIds` for contacts who clicked a specific link in a campaign.
- **Updates**: `AnalyticsEventIngestedHandler` (fed by `BatchEngagementProjectionConsumer`) performs idempotent Painless script upserts via `IEngagementElasticsearchWriter.UpdateAsync(...)`.

### Supporting Interaction Indices

- **`contact-campaign-interactions`**: Document ID `{tenantId:N}:{contactId:N}:{campaignId:N}` tracking `openCount` and `lastOpenedAt`.
- **`contact-link-clicks`**: Individual link-click records (`tenantId`, `contactId`, `campaignId`, `linkId`, `url`, `timestamp`).

---

## 3. Segmentation Query Engine (`InboxHero.SegmentationService`)

```text
Segment.Criteria (recursive tree)
  → ElasticQueryFactory.BuildQuery(criteria, tenantId)
    → Mandatory TermQuery on "tenantId" + recursive AND/OR BoolQuery
      → CriteriaQueryStrategyResolver.GetStrategy(operation)
        → ICriteriaQueryStrategy.BuildQuery(field, value)
```

### Supported `CriteriaOperation` Strategies

Located in `src/Services/InboxHero.SegmentationService/Infrastructure/Elasticsearch/Strategies/`:

| Operation | Strategy | ES Query Pattern |
| --- | --- | --- |
| `Equals` | `EqualsQueryStrategy` | `TermQuery` on `.keyword` |
| `NotEquals` | `NotEqualsQueryStrategy` | `BoolQuery` (`MustNot` → `TermQuery`) |
| `Contains` | `ContainsQueryStrategy` | `WildcardQuery` (`*value*`) on `.keyword` |
| `GreaterThan` | `GreaterThanQueryStrategy` | `RangeQuery` (`Gt`) |
| `LessThan` | `LessThanQueryStrategy` | `RangeQuery` (`Lt`) |
| `HasOpenedCampaign` | `HasOpenedCampaignQueryStrategy` | Terms Lookup on `campaign-engagements/{campaignId:N}` → `openerIds` |
| `HasNotOpenedCampaign` | `HasNotOpenedCampaignQueryStrategy` | `BoolQuery` (`MustNot`) + Terms Lookup on `openerIds` |
| `HasClickedLink` | `HasClickedLinkQueryStrategy` | Terms Lookup on `campaign-engagements/{campaignId:N}` → `clickerIds` |
| `HasNotClickedLink` | `HasNotClickedLinkQueryStrategy` | `BoolQuery` (`MustNot`) + Terms Lookup on `clickerIds` |
| `HasClickedSpecificLink` | `HasClickedSpecificLinkQueryStrategy` | Terms Lookup on `campaign-engagements/{campaignId:N}:{linkId:N}` → `clickerIds` |
| `HasNotClickedSpecificLink` | `HasNotClickedSpecificLinkQueryStrategy` | `BoolQuery` (`MustNot`) + Terms Lookup on `clickerIds` |
| `HasFailedCampaignDelivery` | `HasFailedCampaignDeliveryQueryStrategy` | Terms Lookup on `campaign-engagements/{campaignId:N}` → `failedIds` |

All behavioral strategies use `CampaignEngagementTermsLookup.Build(docId, path)`, which builds a `TermsQuery` on the contact `id` field referencing `ResourceNames.ElasticsearchIndex.CampaignEngagements`.

---

## 4. Rules & Guardrails

1. **Always scope queries by `tenantId`** — both via per-tenant index routing (`GetTenantContactsIndex(tenantId)`) and the mandatory `TermQuery` on `tenantId` in `ElasticQueryFactory`.
2. **Centralize index names** in `ResourceNames.ElasticsearchIndex` — never hardcode index name strings.
3. **Define indices via `IEventIndex` or `IEventIndexTemplate`** and ensure them on startup with `EnsureElasticsearchIndexesAsync()`.
4. **Implement every new criterion as an `ICriteriaQueryStrategy`** registered in DI; `CriteriaQueryStrategyResolver` must throw `BadRequestException` for unsupported operations.
5. **Preserve document ID conventions**: `{tenantId:N}:{id:N}` for contacts, `{campaignId:N}` for campaign engagement arrays, and `{campaignId:N}:{linkId:N}` for per-link clicker arrays.
6. **Check `response.IsValidResponse`** on all Elasticsearch write/update operations and log `response.DebugInformation` on failure (as in `EngagementElasticsearchWriter`).
