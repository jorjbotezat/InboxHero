# Copilot Instructions

## Project Guidelines
- User prefers not to use AuditableEntity fields when they are not needed (avoid audit fields like CreatedAt/LastModifiedAt/Version).

## Squad Integration

This project uses **Squad** for AI agent team coordination. When working on issues:

1. Read `.squad/team.md` for the team roster and member roles.
2. Read `.squad/routing.md` for work routing rules — it maps work types to agents and services to owners.
3. Read `.squad/decisions.md` for team decisions that may affect your work.
4. Read `.squad/identity/wisdom.md` for reusable patterns and conventions.
5. Check `.squad/skills/` for domain-specific knowledge on architecture patterns.

### Agent ↔ Squad Mapping

Each Copilot agent in `.github/agents/` has a corresponding Squad member in `.squad/agents/`:

| Copilot Agent | Squad Member | Charter |
|---------------|--------------|---------|
| `architecture-agent.md` | Architect | `.squad/agents/architect/charter.md` |
| `backend-engineering-agent.md` | Backend | `.squad/agents/backend/charter.md` |
| `frontend-engineering-agent.md` | Frontend | `.squad/agents/frontend/charter.md` |
| `analytics-agent.md` | Analytics | `.squad/agents/analytics/charter.md` |
| `security-agent.md` | Security | `.squad/agents/security/charter.md` |
| `testing-agent.md` | Testing | `.squad/agents/testing/charter.md` |
| `data-engineering-agent.md` | Data | `.squad/agents/data/charter.md` |
| `devops-agent.md` | DevOps | `.squad/agents/devops/charter.md` |
| `elasticsearch-agent.md` | Search | `.squad/agents/search/charter.md` |
| `email-sending-agent.md` | EmailSending | `.squad/agents/email-sending/charter.md` |
| `performance-optimization-agent.md` | Performance | `.squad/agents/performance/charter.md` |
| `akka-net-specialist.md` | AkkaNet | `.squad/agents/akka-net/charter.md` |
| `dotnet-concurrency-specialist.md` | Concurrency | `.squad/agents/concurrency/charter.md` |
