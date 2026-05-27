# Presentation Script — InboxHero AI Experience

> **How to use this:** Read it out loud as written. Pause where you see `[pause]`. Words in *italics* are for emphasis. Don't rush — if you finish a slide before you're done talking, that's fine.
>
> Estimated time: ~25–30 minutes + questions.

---

## Slide 1 — Title

Hey everyone. Thanks for being here.

Today I want to talk about a personal project I've been building for the past several months, called InboxHero. But I'm not here to talk about *what* it does — I'm here to talk about *how it was built*, and specifically, what happened when I started bringing AI into the process.

This is not a success story. It's not a failure story either. It's just an honest account of what actually happened — what worked, what was frustrating, and what genuinely surprised me.

---

## Slide 2 — What This Talk Is

So, quick framing before we dive in.

I started this project to learn. I wanted to properly understand Domain-Driven Design, vertical slice architecture, and .NET Aspire — not just read about them, but actually build something non-trivial with them.

Over time, the project became something I also used to experiment with AI-assisted development. And the one thing I kept coming back to — which I'll mention several times today — is this: *the AI was only useful because there was already something well-structured for it to learn from.* That's the thesis of this whole talk. Keep it in the back of your mind.

---

## Slide 3 — The Spark: BookWorm

It started with a GitHub project called BookWorm.

I'd been reading about DDD and vertical slices for a while, but reading about a pattern is very different from seeing it applied in a real codebase. BookWorm is an open-source .NET project that uses Aspire, DDD, and a clean microservices structure. It was the reference I needed — not a toy, not a tutorial, but a real codebase I could study.

I spent time understanding *why* things were structured the way they were, not just what the folder names were. And then I thought — what if I built something equally complex, but actually mine? Something I had to design, own, and make architectural decisions for?

That question became InboxHero.

---

## Slide 4 — The Learning Goal

So what was I trying to learn?

Four things, mainly. Domain-Driven Design — which sounds straightforward until you're sitting at 11pm trying to figure out where your aggregate boundary is. Vertical slice architecture — which was, honestly, surprisingly freeing once it clicked. One folder, one feature, no guessing where things live. .NET Aspire — which was a revelation. One F5 and you have Kafka, Cosmos DB, Redis, SQL Server, Keycloak, and all eight services running. And finally, email marketing as a domain — complex enough to make all these patterns *mean something*. Multi-tenant, event-driven, real workflows.

---

## Slide 5 — Three Phases

This is the core of the talk, so I want to take a bit more time here.

The project went through three very distinct phases, and each one had a different relationship with AI.

**Phase 1** — I built the first three services completely by hand. No AI shortcuts, no code generation beyond basic autocomplete. I used GitHub Copilot in Visual Studio, but at that point it had no real project context. It could complete a line of code, but it had no idea what the line was *for*. And honestly? That was the right constraint. You don't properly learn a pattern by having it generated for you.

**Phase 2** — By this point I had established patterns. I started using GitHub Copilot more aggressively, through the CLI. And it was genuinely faster. But here's the thing — I was still doing all of the thinking. Every service needed heavy steering. Detailed prompts, constant context-setting, a lot of back and forth. I was typing less, but I wasn't thinking less. The cognitive load didn't really change.

**Phase 3** — This is where things got interesting. I introduced Squad — a system of AI agents, each with a role, a charter, a memory, and access to shared decisions. The difference was that these agents read the codebase before acting. They knew the architecture. They knew what decisions had already been made. And the results were different. The entire Angular frontend — the UI, the mockups, even the logo — was fully AI-written. The only instruction I gave was: *follow vertical slice architecture*. That's it.

---

## Slide 6 — The Services Table

To give you a sense of scale — InboxHero has eight backend services. Three of them I built by hand in Phase 1. Five were AI-assisted in Phase 3.

Notice the storage diversity — Cosmos DB, SQL Server, PostgreSQL, Elasticsearch, Redis, Kafka, Akka.NET. Each service picks the right storage for its problem. The AI agents handled that diversity well, not because they're magic, but because they had the codebase as context. Without that context, they would have just guessed.

---

## Slide 7 — What Is InboxHero?

Quick overview for context.

Eight microservices behind an API Gateway. An Angular SPA. Full authentication via Keycloak. It's genuinely multi-tenant — every piece of data is scoped to a tenant, and that constraint touches every single service. And it's fully event-driven — domain events, the outbox pattern, Kafka. Nothing is fire-and-forget.

It's a real product, not a demo app. That complexity is what made the AI experiments meaningful.

---

## Slide 8 — Architecture Principles

Every service in InboxHero follows the same conventions. Vertical slices, MediatR for CQRS, the outbox pattern for domain events. Same folder structure, same naming conventions, same middleware pipeline.

This consistency turned out to be crucial for Phase 3. When an AI agent reads one service, it essentially understands all of them. The shared libraries — InboxHero.Shared, Shared.Kernel, Shared.Contracts — gave the agents a shared vocabulary. They weren't guessing. They were reading.

---

## Slide 9 — The Squad System

So what is Squad exactly?

It's a system of AI agents, each with a defined charter — their role, their scope, what they're allowed to touch and what they're not. Each agent has a history file that persists across sessions. If the backend agent made a decision last week, it remembers that decision this week. And decisions are shared — if one agent decides something architecturally important, all the other agents know about it too.

My role in this system is coordinator. I describe *what* I want. The squad figures out *how*. That shift — from being the person who figures out how, to being the person who describes what — is bigger than it sounds.

---

## Slide 10 — How a Task Gets Done

In practice, here's what happens when I send a request to the team.

I write a prompt. The coordinator reads it, figures out which agents need to be involved, and spawns them in parallel. Each agent reads the relevant files, does their part, and writes results to a shared inbox. A Scribe agent — which is always running silently in the background — merges those results, updates the shared decision log, and commits everything. Then a PR appears.

The Scribe is one of those things you don't notice until it's not there. It logs every session, keeps history tidy, and makes sure nothing gets lost between sessions.

---

## Slide 11 — Architecture Decisions Caught by AI

One thing that surprised me — the agents would push back.

Not in an annoying way. But if I described a feature that violated the aggregate boundary, or bypassed the outbox pattern, the agent would flag it. "This looks like it's going directly to the database without going through the domain event — is that intentional?"

It wasn't always right. But it made me think. Having an agent that knows your conventions and applies them consistently is like having a second code reviewer who never gets tired and never cuts corners because it's Friday afternoon.

---

## Slide 12 — Bug: The Invisible Contacts Table

Let me give you a concrete example.

At one point, the contacts table in the UI simply wasn't showing up. I described the symptom to the agent. It read the relevant service files, the EF Core configuration, the endpoint — and came back with the root cause. A missing entity configuration in the DbContext. The table existed in the database, but EF Core didn't know about it.

That would have taken me probably an hour of debugging. The agent did it in about thirty seconds of file reads. That's the kind of thing that changes how you think about debugging.

---

## Slide 13 — Bug: User Stuck on /unauthorized

Another one. Users were getting stuck on the /unauthorized page after login. Auth was working — tokens were valid, roles were correct — but the memberships were missing from the claims.

The agent traced the Keycloak flow and spotted it — the `PUT /users/{id}` endpoint replaces the *whole* user representation. I was sending a partial payload, which silently wiped the existing fields, including the tenant membership roles.

What made this faster than usual: I had the **Aspire MCP** connected. It gave the agent live service logs and distributed traces right inside the chat. Instead of me jumping between the Aspire dashboard and the conversation, the agent could read the traces directly — it saw the bad PUT call and the missing claims in the same context window where it was reasoning about the fix. No tab-switching, no copy-pasting log lines.

These are the bugs that are kind of embarrassing to explain in a PR. The agent didn't judge — it just fixed it.

---

## Slide 14 — The Big Session

This is the moment I knew Phase 3 was genuinely different.

I had a cross-cutting feature to implement — it touched the contact model, Cosmos DB, Elasticsearch, several API endpoints, and the Angular UI. Normally that's a week of work, maybe two.

I described it in one prompt and sent it to the team. The Domain agent, Backend agent, Data agent, and Frontend agent all started working in parallel. While I was making coffee, four agents were reading files, making decisions, and writing code.

[pause]

I reviewed the PRs. The work was solid. What would have taken me weeks took about forty-five minutes.

---

## Slide 15 — Live Demo

Okay, let me show you this in practice.

What you see on screen is the actual prompt I'm about to type. Nothing is prepared in advance. The feature is contact custom properties — a real upcoming feature for InboxHero that I haven't built yet.

I'll type the prompt, and you'll watch the coordinator fan out to multiple agents simultaneously. Worth noting — this demo was itself done by Squad. I didn't have time to build it manually between vacation and this project, which is actually the point. When time is short, this is what AI-assisted development looks like.

*[Type the prompt. Let it run. Don't narrate too much — let the tool output speak for itself.]*

---

## Slide 16 — What AI Is Good At

So based on all of this — what is AI actually good at?

Boilerplate that follows an established pattern — excellent. The agents can read one service and reproduce the structure perfectly in a new one. Code review against known conventions — excellent, and consistent in a way humans aren't. Explaining decisions — surprisingly good, especially when there's a history file to draw from. And parallel work — genuinely transformative. Running five agents at the same time is something you simply cannot replicate on your own.

---

## Slide 17 — What AI Is Not Good At

But there are real limitations, and I think it's worth being honest about them.

Ambiguous requirements — the agents will make a decision and keep moving. Sometimes the wrong one. They don't stop and say "I'm not sure about this." They just proceed. Novel architecture problems — they default to patterns they've seen. If you're doing something genuinely new, you need to lead. Integration across service boundaries — each agent works in their domain, and the agent who owns the frontend doesn't naturally think about what the backend agent is doing at the same time. That coordination is still yours. And first principles thinking — AI is very good at "given this pattern, continue it." It is not good at "should we be using this pattern at all?"

---

## Slide 18 — Key Lessons

So, to wrap up — what did I actually learn?

First: structure before AI, not the other way around. Phase 1 wasn't wasted time. It was the foundation that made Phase 3 possible. If the codebase had been messy and inconsistent, the agents would have reproduced that mess, faster.

Second: charters and memory matter. Generic prompts give generic results. Agents that know the codebase, know the decisions, and have a defined scope give specific results.

Third: you still need to know what good looks like. AI speeds up execution. It does not replace judgment. If you can't tell when the output is wrong, you're going to ship wrong things faster.

And fourth: the collaboration model changes. You stop being the person who writes every line, and you become the person who sets direction, reviews output, and catches mistakes. That's a different skill. It takes a while to get comfortable with it.

---

## Slide 19 — Q&A

That's it from me.

If you want to look at the code, it's at github.com/jorjbotezat/InboxHero. The Squad setup — all the agent charters, the decisions log, the history files — is under the `.squad/` folder. If you want to try Squad on your own project, the coordinator instructions are in `.github/agents/squad.agent.md`.

Happy to take questions.

---

> **Timing guide:** Aim for ~1.5 minutes per slide = ~28 minutes. That leaves plenty of room for questions and the demo. If you're running long, slides 6, 7, and 8 can be shortened — they're context, not the story.
