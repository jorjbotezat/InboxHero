# History — Data

> Learnings and context accumulated from working on InboxHero.

- 2026-06-02: CampaignService automation journey persistence uses composite keys `(Id, TenantId)` and a tenant-scoped FK from `JourneyInstances` to `AutomationJourneys` on `(JourneyId, TenantId)`.
- 2026-06-02: Added idempotency guard at DB level with unique index `IX_JourneyInstances_JourneyId_ContactId` to prevent duplicate journey instances for the same contact under concurrent event handling.
- 2026-06-02: `AutomationJourney.Actions` is persisted as JSON (`nvarchar(max)`) with an EF `ValueComparer`, while `TriggerDefinition` is flattened to `TriggerType` and `TriggerSegmentId` columns via `ComplexProperty`.
