# InboxHero Squad — Wisdom

> Reusable patterns and conventions learned from working on InboxHero.

## Architecture

- Every domain event must go through the Outbox Pattern — direct Kafka publishing from domain code is forbidden
- Async communication between services uses Kafka; sync uses gRPC — never HTTP between services
- Each service owns its own database; no shared databases across service boundaries
- Resource names are centralized in `ResourceNames.cs`; topic names in `TopicNames.cs`

## Code Conventions

- Vertical Slice Architecture: each feature lives in `Features/<Entity>/<Operation>/` with Command, Handler, Endpoint, Validator
- CQRS: commands mutate state through domain models and emit events; queries read directly from DbContext or Elasticsearch
- Avoid `AuditableEntity` fields (CreatedAt, LastModifiedAt, Version) when not needed
- Use JSON source generation for serialization performance

## Infrastructure

- All services must be registered in the Aspire AppHost
- Every Kafka topic needs a corresponding DLQ topic
- Redis is used for snapshot caching between CampaignService and downstream consumers
- Elasticsearch powers the segmentation engine with dynamic queries

## Testing

- Use xUnit with NSubstitute for unit tests
- .NET Aspire testing fixtures for integration tests
- Angular: Jasmine + Karma for component tests
