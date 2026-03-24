---
name: "elasticsearch-segmentation"
description: "Building dynamic segmentation queries using Elasticsearch"
domain: "search"
confidence: "high"
source: "manual"
---

## Context
InboxHero's SegmentationService uses Elasticsearch to evaluate dynamic segments — filters that define subsets of contacts for campaign targeting. Segments are stored as rules and translated into Elasticsearch queries at evaluation time.

## Patterns

### Index Design
- **contacts index**: Core contact data (email, name, custom fields, tags)
- **behavioral index**: Engagement data (opens, clicks, sends) denormalized for filtering
- Explicit mappings only — no dynamic mapping in production

### Segment Rule → Query Translation
Segments are defined as rules (e.g., "opened campaign X in last 30 days AND located in US"). The segmentation engine uses a strategy pattern to translate each rule type into an Elasticsearch query clause.

### Query Composition
```
Bool Query
├── must: [required conditions]
├── should: [optional conditions with minimum_should_match]
├── must_not: [exclusion conditions]
└── filter: [non-scoring conditions for performance]
```

### Contact Document Structure
```json
{
  "id": "guid",
  "email": "user@example.com",
  "firstName": "Jane",
  "lastName": "Doe",
  "tags": ["vip", "newsletter"],
  "customFields": { "company": "Acme" },
  "engagement": {
    "lastOpenedAt": "2026-03-15T10:00:00Z",
    "totalOpens": 12,
    "totalClicks": 5
  }
}
```

### Bulk Operations
- Use `_bulk` API for high-volume indexing (contact imports, engagement updates)
- Configurable batch sizes to balance throughput and memory
- Refresh control: `refresh=wait_for` only when immediate visibility is needed

## Examples

```csharp
// Strategy pattern for query building
public interface ISegmentRuleQueryBuilder
{
    QueryContainer Build(SegmentRule rule);
}

// Composing a segment query
var query = new BoolQuery
{
    Must = rules.Select(r => builder.Build(r)).ToList()
};
```

## Anti-Patterns
- Dynamic mapping in production (leads to mapping explosions)
- Querying raw event data instead of pre-aggregated contact documents
- Missing `filter` context for non-scoring conditions (wastes CPU on scoring)
- Unbounded scroll/search-after queries without size limits
- Hardcoding index names instead of using configuration
