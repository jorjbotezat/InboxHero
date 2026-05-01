# 🚀 InboxHero

**InboxHero** is a next-generation, cloud-native **Email Marketing Platform** engineered with **.NET Aspire 13.2** and **Angular 21**. It provides a high-performance, event-driven microservices architecture for managing massive contact lists, designing responsive email templates, and executing high-throughput marketing campaigns with real-time analytics.

[![Build Status](https://img.shields.io/badge/Build-Success-success?style=for-the-badge&logo=github-actions)](https://github.com/your-repo/inboxhero)
[![Platform](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![Frontend](https://img.shields.io/badge/Angular-21.x-DD0031?style=for-the-badge&logo=angular)](https://angular.io/)
[![Orchestration](https://img.shields.io/badge/Aspire-13.2-yellow?style=for-the-badge&logo=dotnet)](https://learn.microsoft.com/en-us/dotnet/aspire/)

---

## 🏛️ Architectural Philosophy

InboxHero is built to handle the complexities of modern email marketing at scale. Our design choices are driven by the need for high availability, reliable eventing, and developer productivity.

### 🧩 Why Microservices?
A monolithic approach would fail to address the diverging resource needs of our features.
- **Resource Heterogeneity**: The `Email Sending Service` (Akka.NET) is CPU and network-intensive, whereas `Contact Management` is I/O-intensive (Cosmos DB). Microservices allow us to scale these independently.
- **Fault Isolation**: A failure in the `Analytics` pipeline doesn't stop the `Sending` service from dispatching scheduled campaigns.
- **Polyglot Persistence**: We use the best tool for each job—Cosmos DB for flexible contact schemas, SQL Server for relational campaign metadata, and Elasticsearch for complex segmentation.

### 📐 Why Domain-Driven Design (DDD)?
Email marketing involves complex business rules (e.g., segment criteria, campaign lifecycle states).
- **Ubiquitous Language**: Ensuring that "Segments," "Campaigns," and "Templates" mean the same thing to developers and business stakeholders.
- **Aggregate Roots**: Services like `CampaignService` act as consistency boundaries, ensuring that a campaign cannot be "Started" unless it is in a "Scheduled" state.

### 🍰 Why Vertical Slice Architecture?
Traditional N-Tier architectures often lead to "spaghetti" where a change in the UI impacts unrelated layers.
- **Feature Co-location**: All code for a specific feature (Endpoint, Request, Handler, Response) lives in a single folder.
- **Reduced Friction**: Developers can implement a new capability without jumping between 5 different projects.
- **Maintainability**: It’s easier to reason about, test, and refactor a single vertical slice than a horizontal layer.

---

## 🏗️ The .NET Aspire Advantage (v13.2)

Managing **11 microservices** and **8 infrastructure components** manually is a developer's nightmare. InboxHero uses **.NET Aspire 13.2** to orchestrate the entire ecosystem.

- **AppHost Orchestration**: A single C# project defines the entire topology—wiring together Kafka, Redis, SQL, and all services with type-safe references.
- **Service Discovery**: No more hardcoded connection strings or port numbers; Aspire handles service resolution automatically.
- **OpenTelemetry by Default**: Every service comes pre-configured with distributed tracing (Jaeger/Otlp), metrics (Prometheus), and structured logging.
- **Developer Inner-Loop**: `dotnet run` from the AppHost starts everything in Docker, including the Angular UI and Keycloak, providing a production-like environment on your local machine.

---

## 🛡️ Identity & Security Deep-Dive

Security is baked into the core of InboxHero using **Keycloak 26** as the OIDC Identity Provider and **Keycloak.AuthServices** for .NET integration.

### 🔑 Authentication Flow
1. **OIDC Handshake**: The Angular UI redirects users to Keycloak for login.
2. **JWT Issuance**: Keycloak issues a signed JWT containing user identity and **tenant memberships**.
3. **Gateway Validation**: The YARP API Gateway validates the JWT signature before routing.
4. **Tenant Context**: The `TenantMiddleware` extracts the `X-Tenant-Id` header and validates it against the user's memberships in the token.

### 🏢 Tenant Isolation & RBAC
We use a **Single Realm, Multi-Tenant** approach. Each tenant is a Keycloak Group.
- **Global Roles**: `PlatformAdmin` has a "God Mode" bypass for infrastructure management.
- **Tenant Roles**: Roles are assigned *per group membership*.

| Role | Scope | Key Permissions |
|---|---|---|
| `TenantOwner` | Tenant | Full control, user invitations, billing |
| `CampaignManager`| Tenant | Create, schedule, and launch campaigns |
| `TemplateDesigner`| Tenant | Design HTML/MJML templates |
| `ContactManager` | Tenant | Manage contacts and dynamic segments |
| `Analyst` | Tenant | View-only access to analytics dashboards |

### ✉️ Invitation Workflow
Managed by the `TenantManagementService`, we use a secure "Shadow User" pattern:
- A `TenantOwner` invites a user via email.
- A disabled user is created in Keycloak.
- A 72-hour single-use token is generated.
- Upon acceptance, the user is enabled, added to the Tenant Group, and assigned roles.

---

## 📂 Service Catalog & Port Mappings

| Service | Port (HTTP/S) | Primary Stack |
|---|---|---|
| **API Gateway** | `5000` / `5001` | YARP, Scalar UI |
| **Contact Management** | `5100` / `5101` | Cosmos DB, Elasticsearch |
| **Segmentation** | `5102` / `5103` | Cosmos DB, Elasticsearch |
| **Email Template** | `5104` / `5105` | SQL Server, Azure Blobs |
| **Analytics** | `5106` / `5107` | PostgreSQL, Redis |
| **Campaign** | `5108` / `5109` | SQL Server, Redis |
| **Email Sending** | `5110` / `5111` | Akka.NET, Mailpit |
| **Engagement Projection**| `5112` / `5113` | Elasticsearch |
| **Tenant Management** | `5114` / `5115` | SQL Server, Keycloak Admin |
| **Angular Web UI** | `4200` | Angular 21, Signals |

---

## 🚀 Getting Started

To get InboxHero running locally, ensure your environment meets the following requirements.

### 📋 Prerequisites

| Tool | Required Version | Purpose |
|---|---|---|
| **.NET SDK** | [10.0.201+](https://dotnet.microsoft.com/download/dotnet/10.0) | Core runtime and compiler |
| **.NET Aspire Workload** | `13.2.x` | Orchestration and Dashboard |
| **Docker Desktop** | Latest (v4.30+) | Containerized infrastructure (Kafka, SQL, etc.) |
| **Node.js** | [22.x LTS](https://nodejs.org/) | Angular frontend development |
| **Azure Functions Tools** | [v4.x](https://github.com/Azure/azure-functions-core-tools) | Background workers and outbox relays |

### 🛠️ One-Time Setup

1. **Install the .NET Aspire Workload:**
   ```powershell
   dotnet workload install aspire
   ```

2. **Clone and Restore:**
   ```bash
   git clone https://github.com/your-repo/InboxHero.git
   cd InboxHero
   dotnet restore
   ```

3. **Install Frontend Dependencies:**
   ```bash
   cd src/Web/InboxHero.Web
   npm install
   ```

### 🏃 Running the Platform

From the root directory, simply run the AppHost project:

```bash
dotnet run --project src/Aspire/InboxHero.AppHost
```

- **Aspire Dashboard**: Automatically opens in your browser.
- **Angular UI**: Accessible at `http://localhost:4200`.
- **API Docs (Scalar)**: Accessible at `http://localhost:5000/scalar/v1`.

---

## 🛠️ Infrastructure Dashboards (Dev)
- **Kafka UI**: `http://localhost:8080`
- **Mailpit**: `http://localhost:8025`
- **Kibana**: `http://localhost:5601`
- **RedisInsight**: `http://localhost:5540`
- **Keycloak**: `http://localhost:18080`
- **API Docs**: `http://localhost:5000/scalar/v1`

---

## 🗺️ Strategic Roadmap

We are evolving InboxHero from a robust prototype into a production-grade enterprise platform. Our roadmap is focused on scalability, intelligence, and seamless developer experience.

### 🎯 Short-Term (Next Sprints)
- [ ] **Cloud-Ready Deployment**: Full integration with `azd` (Azure Developer CLI) for one-command deployment to Azure Container Apps.
- [ ] **Real-Time Analytics Push**: Implementation of **SignalR hubs** in the Analytics service for live dashboard updates without polling.
- [ ] **Bulk Data I/O**: High-performance CSV/Parquet import/export for contacts using **System.IO.Pipelines**.
- [ ] **Enhanced Health Checks**: Custom Aspire dashboard metrics for monitoring Akka.NET actor mailbox saturation and circuit breaker states.

### 🚀 Mid-Term (Scale & Compliance)
- [ ] **Campaign A/B Testing**: Side-by-side template performance tracking with automated winner selection.
- [ ] **Subscription Center**: A self-service portal for recipients to manage preferences and opt-out (unsubscribes).
- [ ] **Webhook Gateway**: Outbound event notifications for third-party integrations (CRM, Slack, etc.).
- [ ] **GDPR / CCPA Toolkit**: Automated "Right to be Forgotten" flows and data portability exports.

### 🔮 Future Vision (AI & Ecosystem)
- [ ] **AI Content Copilot**: Integration with **Semantic Kernel** to generate subject lines and email body content based on segment behavior.
- [ ] **Predictive Send-Time**: ML models to analyze historical open rates and recommend the optimal dispatch window per contact.
- [ ] **Template Marketplace**: A plugin architecture allowing users to share and import community-designed MJML templates.
- [ ] **Multi-Channel Orchestration**: Expanding beyond email to support SMS and Push notifications via a unified delivery API.

---

## 🤝 Contributing
We follow **Vertical Slice Architecture**. When adding a new feature, keep the Endpoint, Request, Handler, and Response co-located within the service's `Features` directory.

---

## 📄 License
MIT License - see [LICENSE](LICENSE) for details.

