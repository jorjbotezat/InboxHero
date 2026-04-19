# Mission Control — InboxHero

> A distributed email marketing platform built with .NET 10, .NET Aspire, and event-driven microservices.
> *"Deliver the right message to the right person at the right time."*

## Coordinator

| Name | Role | Notes |
|------|------|-------|
| Squad | Coordinator | Routes work, enforces handoffs and reviewer gates. Does not generate domain artifacts. |

## Members

| Name | Role | Charter | Status |
|------|------|---------|--------|
| Architect | Architecture Reviewer | `.squad/agents/architect/charter.md` | ✅ Active |
| Backend | Backend Engineer | `.squad/agents/backend/charter.md` | ✅ Active |
| Frontend | Frontend Engineer | `.squad/agents/frontend/charter.md` | ✅ Active |
| Analytics | Analytics Engineer | `.squad/agents/analytics/charter.md` | ✅ Active |
| Security | Security Specialist | `.squad/agents/security/charter.md` | ✅ Active |
| Testing | Quality Owner | `.squad/agents/testing/charter.md` | ✅ Active |
| Data | Data Engineer | `.squad/agents/data/charter.md` | ✅ Active |
| DevOps | DevOps Engineer | `.squad/agents/devops/charter.md` | ✅ Active |
| Search | Elasticsearch Engineer | `.squad/agents/search/charter.md` | ✅ Active |
| EmailSending | Email Pipeline Engineer | `.squad/agents/email-sending/charter.md` | ✅ Active |
| Performance | Performance Engineer | `.squad/agents/performance/charter.md` | ✅ Active |
| AkkaNet | Akka.NET Specialist | `.squad/agents/akka-net/charter.md` | ✅ Active |
| Concurrency | Concurrency Specialist | `.squad/agents/concurrency/charter.md` | ✅ Active |
| Domain | Domain Modeling Agent | `.squad/agents/domain/charter.md` | ✅ Active |
| Scribe | Session Logger | `.squad/agents/scribe/charter.md` | 📋 Silent |
| Ralph | Work Monitor | — | 🔄 Monitor |

## Coding Agent

<!-- copilot-auto-assign: false -->

| Name | Role | Charter | Status |
|------|------|---------|--------|
| @copilot | Coding Agent | — | 🤖 Coding Agent |

### Capabilities

**🟢 Good fit — auto-route when enabled:**
- Bug fixes with clear reproduction steps
- Test coverage (adding missing tests, fixing flaky tests)
- Lint/format fixes and code style cleanup
- Dependency updates and version bumps
- Small isolated features with clear specs
- Boilerplate/scaffolding generation (new feature slices, endpoints)
- Documentation fixes and README updates

**🟡 Needs review — route to @copilot but flag for squad member PR review:**
- Medium features with clear specs and acceptance criteria
- Refactoring with existing test coverage
- API endpoint additions following established Vertical Slice patterns
- Migration scripts with well-defined schemas
- New MediatR command/query handlers

**🔴 Not suitable — route to squad member instead:**
- Architecture decisions and system design
- Multi-service integration requiring Kafka event coordination
- Ambiguous requirements needing clarification
- Security-critical changes (HMAC, encryption, access control)
- Performance-critical paths requiring benchmarking
- Akka.NET actor system changes
- Changes requiring cross-team discussion

### Git Workflow

When working on issues, follow the Squad branching model:
- Branch from `master`: `git checkout master && git pull && git checkout -b squad/{issue-number}-{slug}`
- Create PRs targeting `master`: `gh pr create --base master`
- Use branch naming convention: `squad/{issue-number}-{kebab-case-slug}`

## Project Context

- **Owner:** jorjbotezat
- **Stack:** .NET 10, ASP.NET Core Minimal APIs, MediatR, Angular 21, Kafka, Cosmos DB, SQL Server, PostgreSQL, Redis, Elasticsearch, Akka.NET, .NET Aspire
- **Description:** A distributed email marketing platform managing contacts, segmentation, email templates, campaigns, email delivery, engagement tracking, and analytics
- **Architecture:** Domain-Driven Design, CQRS, Vertical Slice Architecture, Outbox Pattern, Event-Driven Communication
- **Created:** 2026-03-22
