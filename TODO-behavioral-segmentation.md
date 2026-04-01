# TODO: Behavioral Segmentation with Elasticsearch

This document outlines the plan to implement behavioral segmentation based on campaign interaction events.

## Phase 1: Index Design and Mapping

-   [x] **Design the Elasticsearch index structures.** We will create three new indexes:
    -   `contact-campaign-interactions`: A summary index that tracks the interactions of a contact with a specific campaign. This will be the primary index for segmentation.
    -   `contact-link-clicks`: A detailed index that tracks every link click. This will be used for more granular segmentation.
    -   `campaign-engagements`: An index that tracks aggregate engagement metrics per campaign (e.g., total opens/clicks) to support campaign-level behavioral segmentation.
-   [x] **Define the Elasticsearch mappings for the new indexes.** This will include defining the fields, their types, and their indexing options.

## Phase 2: Event Processing and Indexing

-   [x] **Create a new dedicated service for processing campaign interaction events.** This service will be responsible for consuming events from Kafka, transforming them, and indexing them into Elasticsearch. This keeps the `AnalyticsService` focused on HTTP tracking, PostgreSQL analytics, and outbox publication. Let's call it `InboxHero.EngagementProjectionService`.
-   [x] **Add a new Kafka consumer in the `EngagementProjectionService`** on the `analytics-events` topic using a **dedicated consumer group** (e.g. `engagement-projection-analytics-events`) so it reads the same stream as `AnalyticsService` without competing for the existing consumer group's partitions. Deserialize **`AnalyticsEventIngested`** from shared contracts (same payload `AnalyticsService` publishes after open/click tracking) and **filter** to `EventType` values **`EmailOpened`** and **`LinkClicked`** only. Do **not** consume `email-events` for opens/clicks — that topic carries send lifecycle events (e.g. `EmailSent` / `EmailFailed`), not engagement from the pixel/redirect pipeline.
-   [x] **Implement the logic to process `EmailOpened` events.** This will involve:
    -   Deserializing the `AnalyticsEventIngested` payload (after confirming `EventType` is `EmailOpened`).
    -   Updating the `contact-campaign-interactions` index. If the document for the `(ContactId, CampaignId)` pair doesn't exist, create it. If it does, increment the `openCount` and update the `lastOpened` timestamp.
-   [x] **Implement the logic to process `LinkClicked` events.** This will involve:
    -   Deserializing the `AnalyticsEventIngested` payload (after confirming `EventType` is `LinkClicked`).
    -   Creating a new document in the `contact-link-clicks` index for each click.
-   [x] **Integrate the new `EngagementProjectionService` into the Aspire `AppHost`** so it runs as part of the application stack.

## Phase 3: Segmentation Service Integration

-   [x] **Update the `SegmentationService` to query the new Elasticsearch indexes.** This will involve adding new query types to the service.
-   [x] **Add new criteria to the segmentation builder UI.** This will allow users to create segments based on the new behavioral data (e.g., "opened campaign X more than 2 times").
-   [x] **Update the backend logic in the `SegmentationService`** to construct the appropriate Elasticsearch queries based on the new criteria.

## Phase 4: Testing and Validation

-   [x] **Write unit tests for the new `EngagementProjectionService`.**
-   [ ] **Write integration tests** to ensure that events flow correctly from Kafka to Elasticsearch (fixtures or mocks should target **`analytics-events`** / `AnalyticsEventIngested`, not `email-events`).
-   [ ] **Write end-to-end tests** to verify that segments can be created and used based on the new behavioral data.
