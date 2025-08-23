# InboxHero – System Architecture

## 1. Introduction & Goals

InboxHero is a distributed, event-driven **Email Marketing Platform** built on **.NET Aspire** and Azure.  
The system enables users to manage contacts, create segments, design email templates, run campaigns, send emails, and track results.  

### Goals
- Scalable microservices architecture.
- Event-driven with **Kafka** (replacing Service Bus).
- Hybrid storage: **Cosmos DB**, **SQL Server**, and **Elasticsearch**.
- DDD, CQRS, Vertical Slice, and Outbox Pattern for consistency.
- Real-time analytics and dashboards.
- Extensible foundation for **AI-driven email optimization**.

---

## 2. System Context

- **Users** interact with the system through APIs / future Web UI.
- **Microservices** handle core domains:
  - **Contacts**
  - **Segmentation**
  - **Email Templates**
  - **Campaign Management**
  - **Email Sending**
  - **Tracking (Opens & Clicks)**
  - **Analytics & Dashboard**
- **Shared Infrastructure**:
  - Kafka (event bus)
  - Cosmos DB
  - SQL Server
  - Elasticsearch
  - Blob Storage
  - Azure Functions for Outbox & Scheduling

---

## 3. Microservices Overview

| Service              | Description | Storage | Events Published | Events Consumed | External Dependencies |
|----------------------|-------------|---------|------------------|-----------------|-----------------------|
| **Contacts**         | Manages contact CRUD | Cosmos DB + Elasticsearch | ContactCreated, ContactUpdated, ContactDeleted | – | Kafka, Change Feed, Elasticsearch |
| **Segmentation**     | Creates dynamic groups of contacts | Cosmos DB | SegmentCreated, SegmentUpdated | ContactCreated, ContactUpdated, ContactDeleted | Kafka, Elasticsearch |
| **Email Templates**  | Stores templates with versioning | SQL Server + Blob Storage | TemplateCreated, TemplateUpdated, TemplateDeleted | – | Kafka, Blob Storage |
| **Campaign Mgmt**    | Draft, publish, schedule campaigns | SQL Server | CampaignCreated, CampaignPublished, CampaignStarted | SegmentCreated, TemplateCreated | Kafka |
| **Email Sending**    | Sends emails (via Mailhog in dev) | Cosmos DB (history) | EmailSent, EmailFailed | CampaignStarted | Kafka, SMTP/Mailhog |
| **Tracking**         | Tracks opens and link clicks | Cosmos DB + Elasticsearch | EmailOpened, LinkClicked | EmailSent | Kafka, Pixel Redirect, HMAC URLs |
| **Analytics**        | Aggregates events into dashboards | Elasticsearch | – | EmailSent, EmailOpened, LinkClicked, CampaignStarted | Kafka, Elasticsearch |

---

## 4. Cross-Cutting Concerns

- **Outbox Pattern** – Ensures reliability between DB changes and events published to Kafka.
- **ElasticSearch Integration** – Used for contact filtering, segmentation queries, and analytics search.
- **Azure Functions** –  
  - Outbox Processor (polls DB → publishes to Kafka).  
  - Scheduler (triggers campaigns at the right time).  
- **Authentication** – Future: Azure AD B2C or IdentityServer.
- **Resiliency** – Retry policies, Kafka consumer groups, dead letter queues.
- **Observability** – Logging, distributed tracing, metrics.

---

## 5. Roadmap Features

1. Campaign A/B testing  
2. Multi-channel (SMS, Push Notifications)  
3. AI/ML: Send-time optimization  
4. AI-based segmentation  
5. Multi-tenant support  
6. Admin dashboard  
7. GDPR/CCPA compliance features  
8. Campaign approval workflow  
9. Advanced template editor (drag-and-drop)  
10. API keys management  
11. Webhooks for integration  
12. Message retries + poison queue  
13. Data export / import for contacts  
14. Predictive analytics in dashboard  
15. Cost reporting  
16. Subscription preferences center  
17. Role-based access control  
18. Template library marketplace  
19. Plugin system for segmentation rules  
20. Real-time analytics refresh  

---

## 6. Technology Stack

- **Backend**: .NET 8, Aspire
- **Architecture**: DDD, CQRS, Event-Driven, Vertical Slice
- **Messaging**: Kafka (Outbox integration)
- **Databases**: Cosmos DB, SQL Server, Elasticsearch
- **Storage**: Azure Blob Storage
- **Scheduling**: Azure Functions
- **Email Delivery**: SMTP (Mailhog for dev), future SendGrid/Azure Comm
- **Monitoring**: OpenTelemetry, Application Insights
- **CI/CD**: GitHub Actions (future)

---

## 7. Why Microservices?

- **Scalability** – Scale email sending independently of segmentation.  
- **Flexibility** – Each service can evolve independently.  
- **Resilience** – Failures are isolated.  
- **Polyglot persistence** – Best DB for each domain.  
- **Event-driven** – Kafka decouples services.  

### Why not Monolith?
- Would become too complex to scale email sending separately.  
- Harder to adopt multiple storage technologies.  
- Tightly coupled deployments.  

### Why not SOAP?
- Outdated, lacks support for real-time event-driven communication.  
- Kafka-based messaging provides much more flexibility.  

---

## 8. Next Steps

- Finish Kafka refactor for all services.  
- Implement Analytics service with Elasticsearch.  
- Add Authentication & RBAC.  
- Extend Dashboard with real-time stats.  
- Explore ML-based campaign optimization.  
