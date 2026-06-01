# History — EmailSending

> Learnings and context accumulated from working on InboxHero.

- Added `journey-events` consumer wiring in `EmailSendingService` with dedicated group id `email-journey-events-consumer` to isolate offsets from campaign event consumption.
- Implemented `JourneyEmailTriggeredEventHandler` to fetch template HTML from EmailTemplateService over gRPC, rewrite links for tracking, parse Fluid once per event, and dispatch via the existing `EmailSenderActor` send path.
- Preserved campaign dispatch flow by leaving `TenantCoordinatorActor` + `CampaignCoordinatorActor` message contracts unchanged; journey sends use a dedicated registered sender actor and do not alter campaign cache orchestration.
