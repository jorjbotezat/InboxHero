### 20260530-183954: User directive
**By:** george.botezat (via Copilot)
**What:** If a test requires mocking an external service (database, Kafka, Redis, HTTP client, Elasticsearch), write an integration test instead. Mocking infrastructure is a test smell — it means the test boundary is wrong. NSubstitute is reserved for domain interfaces and pure logic only.
**Why:** User request — captured for team memory
