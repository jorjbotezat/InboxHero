# Architect Decision: EventCatalog Directory Structure

**By:** Architect Agent  
**Date:** 2026-06-01  
**Status:** Implemented — scaffold written to `docs/eventcatalog/`

---

## Decision

The EventCatalog for InboxHero is structured under `docs/eventcatalog/` with four
top-level directories: `domains/`, `services/`, `events/`, and `channels/`.

---

## Directory Layout

```
docs/eventcatalog/
├── eventcatalog.config.js
├── CATALOG_PLAN.md
├── domains/           (4 bounded contexts)
├── services/          (10 services including AzureFunctions apps)
├── events/            (22 domain events/messages)
└── channels/          (6 Kafka topics)
```

---

## Bounded Context Domains

| Domain | Services |
|---|---|
| `ContactManagement` | ContactManagementApi, SegmentationService, AzureFunctions.OutboxPublisher |
| `EmailDelivery` | EmailTemplateService, CampaignService, EmailSendingService, CampaignService.AzureFunctions |
| `Analytics` | AnalyticsService, EngagementProjectionService |
| `Platform` | TenantManagementService |

---

## Rationale

- **Channels** (Kafka topics) are separated from events because multiple event types
  ride the same topic. Channels carry consumer group registrations and DLQ references.
- **AzureFunctions apps are modeled as services** because they are event producers
  in the architecture and need to appear in producer/consumer graphs.
- **Domains align with DDD bounded contexts** — not technical layers.
- **`ApiGateway` is excluded** — it has no event producers or consumers.

---

## Known Gaps Flagged in Catalog

| Gap | Location |
|---|---|
| `ContactSchemaCreated`/`ContactSchemaUpdated` have no consumers | `events/ContactSchemaCreated`, `events/ContactSchemaUpdated` |
| `template-events` has no consumers | `channels/template-events.mdx` |
| `TenantCreatedDomainEvent` not wired to Kafka | `services/TenantManagementService/index.mdx` |
| `InteractionProcessorService` is empty/placeholder | `CATALOG_PLAN.md` clarifications section |

---

## References

- Source of truth: `docs/eventcatalog/CATALOG_PLAN.md`
- Config: `docs/eventcatalog/eventcatalog.config.js`
- EventCatalog upstream: https://github.com/event-catalog/eventcatalog
