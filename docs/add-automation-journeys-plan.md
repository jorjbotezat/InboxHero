# Implementation Plan: Automation Journeys

## Objective
Create a new "Triggered Campaigns" feature by introducing an `AutomationJourney` entity. This will allow tenants to configure workflows triggered in real-time when a contact is created or updated and meets specific criteria (e.g., matching a Segment).

## Background & Motivation
Triggered campaigns should be highly responsive. By listening to contact lifecycle events (`ContactCreated`, `ContactUpdated`), the system can evaluate in real-time whether a contact has entered a segment, rather than relying on delayed polling. The `AutomationJourney` aggregate will reside within the existing `CampaignService`, ensuring cohesive marketing logic.

## Scope & Impact
- **Service:** `InboxHero.CampaignService` (No new microservice needed).
- **Domain:** Introduce `AutomationJourney` and `JourneyInstance` aggregate roots within the `CampaignService`.
- **Execution Engine:** Event-driven. The service listens to contact changes, checks them against active journey criteria via the `SegmentationService`, and triggers workflows.
- **Frontend (Angular UI):** Add an "Automations" section to define triggers (Select Segment) and actions.

## Proposed Solution
1. **AutomationJourney Aggregate:** 
   - Properties: `Id`, `TenantId`, `Name`, `Status` (Draft, Active, Paused).
   - Contains a `TriggerDefinition` (`Type = "SegmentCriteria"`, `SegmentId = [Guid]`).
   - Contains a sequence of `JourneyAction`s (e.g., `Type = "SendEmail"`, `TemplateId = "abc"`).
2. **Execution Engine (in CampaignService):** 
   - `CampaignService` consumes `ContactCreatedIntegrationEvent` and `ContactUpdatedIntegrationEvent`.
   - When an event is received, the handler queries `CampaignDbContext` for all `Active` journeys.
   - It filters out any journeys where a `JourneyInstance` already exists for this `ContactId` (preventing duplicate triggers).
   - For the remaining journeys, it calls the `SegmentationService` (via gRPC) to check: "Does this `ContactId` currently match this `SegmentId`?".
   - If the `SegmentationService` returns true, it creates a `JourneyInstance` and executes the first action (e.g., dispatching `SendTransactionalEmailCommand`).

## Implementation Steps

### 0. Branch Creation & Documentation
- Create a new git branch (e.g., `feature/automation-journeys`).
- Save a copy of this implementation plan to the repository at `docs/add-automation-journeys-plan.md` for offline reading.

### 1. Domain Layer Updates (CampaignService)
- Create `src/Services/InboxHero.CampaignService/Domain/AutomationJourneyAggregate/AutomationJourney.cs`.
- Create `JourneyInstance` aggregate to track execution state per contact (`JourneyId`, `ContactId`, `CurrentStep`, `Status`).
- Define Enums: `JourneyStatus`, `TriggerType`, `ActionType`.

### 2. Infrastructure Layer Updates (CampaignService)
- Add `DbSet<AutomationJourney>` and `DbSet<JourneyInstance>` to `CampaignDbContext`.
- Create Entity Type Configurations for the new aggregates and generate EF Core migrations.

### 3. Application Layer & Execution Engine
- Implement CRUD endpoints for `AutomationJourney` in `src/Services/InboxHero.CampaignService/Features/Journeys/`.
- Implement `ContactCreatedIntegrationEventHandler` and `ContactUpdatedIntegrationEventHandler` in `CampaignService`.
- Update `SegmentationService` gRPC service to include a new `EvaluateContactAgainstSegment(ContactId, SegmentId)` endpoint (running an Elasticsearch filter on the specific document).
- Implement the Action Executor logic in `CampaignService` to publish `SendTransactionalEmailCommand` upon journey start.

### 4. Frontend / UI Updates (Angular)
- Create a new "Automations" module.
- Build a UI to list, create, and activate journeys.
- Build a simple form-based builder:
  - **Trigger Selection:** A dropdown to pick an existing Segment.
  - **Action Selection:** A dropdown to pick an Email Template to send.

### 5. Verification & Testing
- Unit tests: Verify `JourneyInstance` creation and duplicate prevention logic.
- Integration tests: Verify the event handlers correctly call `SegmentationService` and trigger actions on a match.
- E2E Tests: Verify creating an automation, updating a contact to match the segment, and ensuring the email is sent in real-time.
