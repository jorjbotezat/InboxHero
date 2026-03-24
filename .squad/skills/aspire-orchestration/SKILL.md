---
name: "aspire-orchestration"
description: "Orchestrating InboxHero services with .NET Aspire AppHost"
domain: "infrastructure"
confidence: "high"
source: "manual"
---

## Context
InboxHero uses .NET Aspire to orchestrate all services, databases, message brokers, and infrastructure in a unified development and deployment model. The AppHost project defines the complete distributed application topology.

## Patterns

### AppHost Structure
The `InboxHero.AppHost/Program.cs` defines all resources:
- Service projects (APIs, background services)
- Databases (Cosmos DB, SQL Server, PostgreSQL)
- Message brokers (Kafka)
- Cache (Redis)
- Search (Elasticsearch)

### Resource Naming
- All resource names are centralized in `ResourceNames.cs` (`src/Aspire/InboxHero.Shared.Aspire/`)
- All Kafka topic names are centralized in `TopicNames.cs`
- Never hardcode resource names in service code

### Service Registration
```csharp
var campaigns = builder.AddProject<Projects.InboxHero_CampaignService>(ResourceNames.CampaignService)
    .WithReference(sqlServer)
    .WithReference(redis)
    .WithReference(kafka);
```

### Adding a New Service
1. Register in Aspire AppHost with `AddProject`
2. Add constant in `ResourceNames.cs`
3. Define Kafka topics in `TopicNames.cs`
4. Configure Kafka topic creation in AppHost
5. Add gateway route if externally exposed
6. Update `architecture.md`

### Adding a Kafka Topic
1. Define topic constant in `TopicNames.cs`
2. Add creation in AppHost
3. Add corresponding DLQ topic
4. Update architecture documentation

## Examples

```csharp
// ResourceNames.cs
public static class ResourceNames
{
    public const string CampaignService = "campaign-service";
    public const string AnalyticsService = "analytics-service";
    // ...
}

// TopicNames.cs
public static class TopicNames
{
    public const string CampaignEvents = "campaigns-events";
    public const string CampaignEventsDlq = "campaigns-events-dlq";
    // ...
}
```

## Anti-Patterns
- Hardcoding connection strings in service code
- Creating services without Aspire registration
- Missing DLQ topics for Kafka topics
- Resource names scattered across different files instead of `ResourceNames.cs`
- Starting services without proper resource references in AppHost
