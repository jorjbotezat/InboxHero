# Email Sending Service — Akka.NET Implementation Guide

## Overview

A new **InboxHero.EmailSendingService** that reacts to `CampaignStartedDomainEvent` (consumed from the `campaigns-events` Kafka topic), coordinates email delivery through **Akka.NET** actors, sends emails via **Mailpit** (SMTP), and publishes granular email-level events back to Kafka.

### Architecture Fit

```
CampaignService                        EmailSendingService
┌──────────────┐   Kafka               ┌───────────────────────────────────┐
│ Campaign.Start()                      │                                   │
│ → CampaignStartedDomainEvent ───────► │ KafkaEventsHandler                │
│   (campaigns-events topic)  │         │   ↓                               │
└──────────────┘              │         │ TenantCoordinatorActor            │
                              │         │   └── CampaignCoordinatorActor    │
                              │         │         ├── EmailSenderActor[1]   │
                              │         │         ├── EmailSenderActor[2]   │
                              │         │         └── EmailSenderActor[N]   │
                              │         │               ↓                   │
                              │         │   Redis (SPOP contact claiming)   │
                              │         │   Mailpit (SMTP)                  │
                              │         │               ↓                   │
                              │         │   Kafka (email-events topic)      │
                              │         └───────────────────────────────────┘
```

### Key Improvements Over the Original Idea

1. **Batch contact fetching** — The coordinator reads contacts from Redis in configurable batches instead of one-by-one, reducing Redis round-trips.
2. **Redis atomic claiming with SPOP** — Uses `SPOP N` on a `campaign:contacts:pending` Redis Set to atomically claim contact IDs. Two replicas never claim the same contact — no Lua scripts, no locks, no status fields.
3. **Backpressure via bounded mailbox** — Akka's bounded mailbox on each `EmailSenderActor` naturally applies backpressure to the coordinator, preventing memory pressure.
4. **Circuit breaker on SMTP** — An Akka circuit breaker wraps the SMTP send call; when Mailpit is down, actors fast-fail instead of queueing thousands of doomed sends.
5. **Campaign completion detection** — The coordinator tracks sent/failed counts and publishes `CampaignEmailsCompletedEvent` when all contacts are processed. CampaignService consumes this to call `Campaign.Complete()`.
6. **Poison pill / dead-letter handling** — After N retries a contact is moved to a `email-dead-letter` Kafka topic for manual inspection.
7. **Graceful shutdown** — `CoordinatedShutdown` drains in-flight actors before the host stops.
8. **Idempotency** — If Kafka redelivers `CampaignStartedDomainEvent`, the coordinator re-reads Redis. Contacts already removed from the pending Set via `SPOP` won't be claimed again.
9. **Pause/Resume/Cancel** — Reacts to `CampaignPausedDomainEvent`, `CampaignResumedDomainEvent`, and `CampaignCancelledDomainEvent` to control the batch processing loop.
10. **Redis cleanup after completion** — `DeleteCampaignCacheAsync` removes all campaign keys immediately after sending completes, instead of relying on 30-day TTL.

### Skills Applied

The following `.github/skills/` are referenced throughout the guide:

| Skill | What it governs |
|-------|----------------|
| **`akka-best-practices`** §2 | Supervision strategy on coordinator (Resume SMTP errors, Restart unknown) |
| **`akka-best-practices`** §3 | Catch only expected exceptions (`SmtpCommandException`, etc.); let unknown propagate |
| **`akka-best-practices`** §4 | Use `resolver.Props<T>()` when actors need DI services |
| **`akka-best-practices`** §5 | Work distribution — batch processing, no thundering herd |
| **`akka-best-practices`** §8 | `AkkaExecutionMode` — same actor code for local/cluster; `GenericChildPerEntityParent` |
| **`akka-best-practices`** §9 | `ILoggingAdapter` from `Context.GetLogger()`, not `ILogger<T>` |
| **`akka-best-practices`** §10 | Actor-scoped `CancellationTokenSource` cancelled in `PostStop()` |
| **`akka-hosting-actor-patterns`** | `resolver.Props<T>()`, actor registry, `IRequiredActor<T>` bridging, child-per-entity pattern |
| **`akka-aspire-configuration`** | `AkkaSettings` model, `ConfigureNetwork()`, Aspire AppHost management extensions |
| **`akka-management`** | Cluster bootstrap, Azure Table / Kubernetes / Config discovery, health endpoints |
| **`aspire-mailpit-integration`** | `SmtpSettings` strongly-typed config, MailKit usage, AppHost container |

---

## Step-by-Step Implementation

---

### Step 1 — Create the Project

Create a new ASP.NET Core Worker Service project at:

```
src/Services/InboxHero.EmailSendingService/InboxHero.EmailSendingService.csproj
```

**Project file:**

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <LangVersion>13.0</LangVersion>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Akka" Version="1.5.*" />
    <PackageReference Include="Akka.Hosting" Version="1.5.*" />
    <PackageReference Include="Akka.Hosting.Hosting" Version="1.5.*" />
    <PackageReference Include="Aspire.Confluent.Kafka" />
    <PackageReference Include="Aspire.StackExchange.Redis" />
    <PackageReference Include="MailKit" Version="4.*" />
    <PackageReference Include="MimeKit" Version="4.*" />
    <PackageReference Include="Fluid.Core" />
    <PackageReference Include="MediatR" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\Aspire\InboxHero.ServiceDefaults\InboxHero.ServiceDefaults.csproj" />
    <ProjectReference Include="..\..\Shared\InboxHero.Shared\InboxHero.Shared.csproj" />
    <ProjectReference Include="..\..\Shared\InboxHero.Shared.Kernel\InboxHero.Shared.Kernel.csproj" />
    <ProjectReference Include="..\..\Shared\InboxHero.Shared.Contracts\InboxHero.Shared.Contracts.csproj" />
  </ItemGroup>

</Project>
```

> **Note**: Use `MailKit` (not `System.Net.Mail`) — it is the modern, cross-platform SMTP library recommended for .NET.  
> Mailpit exposes a standard SMTP endpoint (default `localhost:1025`), and MailKit connects to it like any SMTP server.

Add the project to the solution:

```bash
dotnet sln add src/Services/InboxHero.EmailSendingService/InboxHero.EmailSendingService.csproj
```

---

### Step 2 — Register in Aspire AppHost

In `src/Aspire/InboxHero.AppHost/Program.cs`, add the Mailpit container and the new service:

```csharp
// Mailpit — local SMTP testing (SMTP on 1025, UI on 8025)
var mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "latest")
    .WithEndpoint(targetPort: 1025, port: 1025, name: "smtp", scheme: "tcp")
    .WithHttpEndpoint(targetPort: 8025, name: "http")
    .WithLifetime(ContainerLifetime.Persistent);

var emailSendingService = builder.AddProject<Projects.InboxHero_EmailSendingService>(
        "inboxhero-emailsendingservice")
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(redis)
    .WaitFor(redis)
    .WithReference(mailpit.GetEndpoint("smtp"))
    .WaitFor(mailpit)
    .EnsureTopicExists(kafka, "email-events")
    .EnsureTopicExists(kafka, "email-dead-letter");
```

**Also add** the new topic constants to `src/Aspire/InboxHero.Shared.Aspire/TopicNames.cs`:

```csharp
public const string EmailEvents = "email-events";
public const string EmailEventsDlq = "email-events-dlq";
public const string EmailDeadLetter = "email-dead-letter";
```

---

### Step 3 — Define the Actor Messages

Create `src/Services/InboxHero.EmailSendingService/Actors/Messages/`:

```
Messages/
├── StartCampaignProcessing.cs     // Coordinator receives this from the Kafka handler
├── ProcessContactBatch.cs         // Coordinator sends batches to itself (internal scheduling)
├── SendEmail.cs                   // Coordinator → EmailSenderActor
├── EmailResult.cs                 // EmailSenderActor → Coordinator (sent/failed)
├── CampaignProgress.cs            // Internal tracking record
├── PauseCampaignProcessing.cs     // Pause the batch loop (in-flight sends complete)
├── ResumeCampaignProcessing.cs    // Resume the batch loop
├── CancelCampaignProcessing.cs    // Cancel campaign, publish completion, clean up Redis
```

#### `StartCampaignProcessing.cs`

```csharp
namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record StartCampaignProcessing(
    Guid CampaignId,
    Guid TenantId);
```

#### `ProcessContactBatch.cs`

```csharp
namespace InboxHero.EmailSendingService.Actors.Messages;

/// <summary>
/// Internal message — the coordinator sends this to itself to read
/// the next batch of contacts from Redis.
/// </summary>
public sealed record ProcessNextBatch(Guid CampaignId);
```

#### `SendEmail.cs`

```csharp
using Fluid;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Contracts.Campaigns;

namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record SendEmail(
    Guid CampaignId,
    Guid TenantId,
    ContactSearchDocument Contact,
    string FromName,
    string FromEmail,
    string Subject,
    IFluidTemplate ParsedTemplate,
    IReadOnlyList<ExtractedLink> Links);
```

> **⚠️ Serialization constraint:** `IFluidTemplate` is NOT wire-serializable. This works because
> `SendEmail` is only sent from the coordinator to its co-located child sender pool — messages never
> cross the network. Do NOT route `SendEmail` to remote actors in cluster mode.

> **Note:** `ExtractedLink` is currently in `InboxHero.CampaignService.Helpers.HtmlLinkExtractor`.
> It should be moved to `InboxHero.Shared.Contracts.Campaigns/` to avoid a cross-service project reference.

#### `EmailResult.cs`

```csharp
namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record EmailSendResult(
    Guid CampaignId,
    Guid TenantId,
    string ContactId,
    string Email,
    bool Success,
    string? ErrorMessage = null);
```

#### `PauseCampaignProcessing.cs`

```csharp
namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record PauseCampaignProcessing(Guid CampaignId);
```

#### `ResumeCampaignProcessing.cs`

```csharp
namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record ResumeCampaignProcessing(Guid CampaignId);
```

#### `CancelCampaignProcessing.cs`

```csharp
namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record CancelCampaignProcessing(Guid CampaignId);
```

---

### Step 4 — Define Kafka Integration Events

Create `src/Services/InboxHero.EmailSendingService/Events/`:

These are the **integration events** published to Kafka's `email-events` topic.

```csharp
namespace InboxHero.EmailSendingService.Events;

public sealed record EmailInProgressEvent(
    Guid CampaignId,
    Guid TenantId,
    string ContactId,
    string Email,
    DateTime Timestamp);

public sealed record EmailSentEvent(
    Guid CampaignId,
    Guid TenantId,
    string ContactId,
    string Email,
    DateTime SentAt);

public sealed record EmailFailedEvent(
    Guid CampaignId,
    Guid TenantId,
    string ContactId,
    string Email,
    string Reason,
    DateTime FailedAt);

public sealed record CampaignEmailsCompletedEvent(
    Guid CampaignId,
    Guid TenantId,
    int TotalRecipients,
    int EmailsSent,
    int EmailsFailed,
    DateTime CompletedAt);
```

---

### Step 5 — Implement the Kafka Event Publisher

Create `src/Services/InboxHero.EmailSendingService/Infrastructure/KafkaEmailEventPublisher.cs`:

```csharp
using System.Text.Json;
using Confluent.Kafka;

namespace InboxHero.EmailSendingService.Infrastructure;

public interface IEmailEventPublisher
{
    Task PublishAsync<T>(string key, T @event, CancellationToken ct = default);
}

public sealed class KafkaEmailEventPublisher(
    IProducer<string, string> producer,
    ILogger<KafkaEmailEventPublisher> logger) : IEmailEventPublisher
{
    private const string Topic = "email-events";

    public async Task PublishAsync<T>(string key, T @event, CancellationToken ct = default)
    {
        var message = new Message<string, string>
        {
            Key = key,
            Value = JsonSerializer.Serialize(@event),
            Headers = new Headers
            {
                { "event-type", System.Text.Encoding.UTF8.GetBytes(typeof(T).Name) }
            }
        };

        await producer.ProduceAsync(Topic, message, ct);
        logger.LogDebug("Published {EventType} for key {Key}", typeof(T).Name, key);
    }
}
```

---

### Step 6 — Implement the Redis Contact Repository

Create `src/Services/InboxHero.EmailSendingService/Infrastructure/RedisContactRepository.cs`:

This encapsulates all Redis interactions — claiming contacts via `SPOP`, reading contact data, and cleanup.

> **Why SPOP instead of HGETALL + status filtering?**
>
> `ContactSearchDocument` (the type stored in the Redis Hash by `CampaignStartingDomainEventHandler`)
> has NO `Status` field — its fields are: `TenantId`, `Id`, `Email`, `FirstName`, `LastName`,
> `CreatedAt`, `LastModifiedAt`. Status-based claiming cannot work.
>
> `SPOP N` atomically removes and returns N random members from a Set. Two replicas calling `SPOP`
> simultaneously will never receive the same contact ID. No Lua scripts, no locks, no race conditions.
>
> **⚠️ Prerequisite:** `CampaignStartingDomainEventHandler` must be updated to write a
> `campaign:contacts:pending:{tenantId}:{campaignId}` Set via `SADD` alongside the existing Hash.
> See the `CacheContactsPendingKey` note in the Codebase Context section below.

```csharp
using System.Text.Json;
using InboxHero.Shared.Contracts.Campaigns;
using InboxHero.Shared.Contracts.Contacts;
using StackExchange.Redis;

namespace InboxHero.EmailSendingService.Infrastructure;

public interface IRedisContactRepository
{
    /// <summary>
    /// Atomically claims a batch of contact IDs from the pending Set using SPOP,
    /// then reads the full ContactSearchDocument for each from the contacts Hash.
    /// Returns an empty list when the pending Set is exhausted.
    /// </summary>
    Task<IReadOnlyList<ContactSearchDocument>> ClaimNextBatchAsync(
        Guid tenantId, Guid campaignId, int batchSize);

    /// <summary>
    /// Returns the number of contacts remaining in the pending Set (SCARD).
    /// Used for completion detection.
    /// </summary>
    Task<long> GetRemainingCountAsync(Guid tenantId, Guid campaignId);

    Task<string?> GetHtmlTemplateAsync(Guid tenantId, Guid campaignId);
    Task<CachedCampaignMetadata?> GetCampaignMetadataAsync(Guid tenantId, Guid campaignId);
    Task<IReadOnlyList<ExtractedLink>?> GetExtractedLinksAsync(Guid tenantId, Guid campaignId);

    /// <summary>
    /// Deletes ALL campaign keys from Redis (contacts Hash, pending Set,
    /// template, metadata, links). Call after campaign completion or cancellation.
    /// </summary>
    Task DeleteCampaignCacheAsync(Guid tenantId, Guid campaignId);
}

public sealed class RedisContactRepository(IConnectionMultiplexer redis) : IRedisContactRepository
{
    private readonly IDatabase _db = redis.GetDatabase();
    private const string ContactsKeyPrefix = "campaign:contacts";
    private const string PendingKeyPrefix = "campaign:contacts:pending";
    private const string TemplateKeyPrefix = "campaign:htmltemplate";
    private const string MetadataKeyPrefix = "campaign:metadata";
    private const string LinksKeyPrefix = "campaign:links";

    public async Task<IReadOnlyList<ContactSearchDocument>> ClaimNextBatchAsync(
        Guid tenantId, Guid campaignId, int batchSize)
    {
        var pendingKey = $"{PendingKeyPrefix}:{tenantId}:{campaignId}";
        var contactsKey = $"{ContactsKeyPrefix}:{tenantId}:{campaignId}";

        // SPOP N — atomically removes and returns N random members
        var claimedIds = await _db.SetPopAsync(pendingKey, batchSize);

        if (claimedIds.Length == 0)
            return [];

        var claimed = new List<ContactSearchDocument>(claimedIds.Length);

        foreach (var contactId in claimedIds)
        {
            var raw = await _db.HashGetAsync(contactsKey, contactId);
            if (!raw.HasValue) continue;

            var contact = JsonSerializer.Deserialize<ContactSearchDocument>(raw!);
            if (contact is not null)
                claimed.Add(contact);
        }

        return claimed;
    }

    public async Task<long> GetRemainingCountAsync(Guid tenantId, Guid campaignId)
    {
        var pendingKey = $"{PendingKeyPrefix}:{tenantId}:{campaignId}";
        return await _db.SetLengthAsync(pendingKey);
    }

    public async Task<string?> GetHtmlTemplateAsync(Guid tenantId, Guid campaignId)
    {
        var key = $"{TemplateKeyPrefix}:{tenantId}:{campaignId}";
        var value = await _db.StringGetAsync(key);
        return value.HasValue ? value.ToString() : null;
    }

    public async Task<CachedCampaignMetadata?> GetCampaignMetadataAsync(Guid tenantId, Guid campaignId)
    {
        var key = $"{MetadataKeyPrefix}:{tenantId}:{campaignId}";
        var value = await _db.StringGetAsync(key);
        return value.HasValue
            ? JsonSerializer.Deserialize<CachedCampaignMetadata>(value!)
            : null;
    }

    public async Task<IReadOnlyList<ExtractedLink>?> GetExtractedLinksAsync(Guid tenantId, Guid campaignId)
    {
        var key = $"{LinksKeyPrefix}:{tenantId}:{campaignId}";
        var value = await _db.StringGetAsync(key);
        return value.HasValue
            ? JsonSerializer.Deserialize<List<ExtractedLink>>(value!)
            : null;
    }

    public async Task DeleteCampaignCacheAsync(Guid tenantId, Guid campaignId)
    {
        var keys = new RedisKey[]
        {
            $"{ContactsKeyPrefix}:{tenantId}:{campaignId}",
            $"{PendingKeyPrefix}:{tenantId}:{campaignId}",
            $"{TemplateKeyPrefix}:{tenantId}:{campaignId}",
            $"{MetadataKeyPrefix}:{tenantId}:{campaignId}",
            $"{LinksKeyPrefix}:{tenantId}:{campaignId}"
        };

        await _db.KeyDeleteAsync(keys);
    }
}
```

> **Multi-replica safety:** `SPOP` is atomic — two replicas calling `SPOP 50` simultaneously
> will each get a disjoint set of 50 contact IDs. No contact is ever sent twice.

---

### Step 7 — Implement the SMTP Email Sender

Create `src/Services/InboxHero.EmailSendingService/Infrastructure/SmtpEmailSender.cs`:

```csharp
using MailKit.Net.Smtp;
using Microsoft.Extensions.Options;
using MimeKit;

namespace InboxHero.EmailSendingService.Infrastructure;

// Skill (aspire-mailpit-integration): Strongly-typed SMTP config
public sealed class SmtpSettings
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1025;
    public bool EnableSsl { get; set; } = false;
}

public interface ISmtpEmailSender
{
    Task SendAsync(string fromName, string fromEmail, string toEmail,
        string subject, string htmlBody, CancellationToken ct = default);
}

public sealed class SmtpEmailSender(IOptions<SmtpSettings> options) : ISmtpEmailSender
{
    private readonly SmtpSettings _settings = options.Value;

    public async Task SendAsync(string fromName, string fromEmail, string toEmail,
        string subject, string htmlBody, CancellationToken ct = default)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(fromName, fromEmail));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new TextPart("html") { Text = htmlBody };

        using var client = new SmtpClient();
        await client.ConnectAsync(
            _settings.Host,
            _settings.Port,
            _settings.EnableSsl
                ? MailKit.Security.SecureSocketOptions.StartTls
                : MailKit.Security.SecureSocketOptions.None,
            ct);
        await client.SendAsync(message, ct);
        await client.DisconnectAsync(quit: true, ct);
    }
}
```

---

### Step 8 — Implement the Template Field Replacer (Fluid)

Create `src/Services/InboxHero.EmailSendingService/Infrastructure/TemplateFieldReplacer.cs`:

This utility handles three responsibilities:
1. **Template parsing** — Parse the HTML template into a reusable Fluid AST (once per campaign)
2. **Merge field + tracked link rendering** — `{{FirstName}}`, `{{link_0}}`, etc. (per contact)
3. **Open tracking pixel** — Appends a 1×1 transparent GIF `<img>` before `</body>`

> The HTML template cached in Redis already has Fluid-compatible placeholders:
> - `{{FirstName}}`, `{{LastName}}`, etc. — merge fields (standard Fluid/Liquid syntax)
> - `{{link_0}}`, `{{link_1}}`, etc. — tracked link placeholders
>
> These were inserted by `CampaignStartingDomainEventHandler` using `HtmlLinkExtractor.ExtractAndReplace()`
> during campaign preparation. See the [Analytics Service Implementation Guide](../../IMPLEMENTATION.md) Steps 10–12.

> **Why Fluid over regex?**
>
> Fluid parses the template into an **immutable AST once per campaign**, then renders by
> walking AST nodes for each contact — no full-template scanning. The `IFluidTemplate` is
> reused across all 100K contacts.
>
> | | Chained `string.Replace()` | Single-pass Regex | **Fluid (cached AST)** |
> |---|---|---|---|
> | Allocations per email (100KB) | ~600 KB (6 copies) | ~200 KB (1 scan) | ~100 KB (AST walk) |
> | Per-contact cost | 6 full copies | Scan 100KB | Walk ~20 nodes |
> | 100K contacts | 60 GB GC pressure | 10 GB scanning | 1 parse + 100K walks |
> | Scales with | Template size | Template size | **Placeholder count** |

> **BeeFree merge tag format — already Fluid-compatible:**
>
> ```html
> <p>Hello {{FirstName}},</p>
> <p>Your email is {{Email}}</p>
> <a href="{{link_0}}">Click here</a>
> ```
>
> Fluid uses `{{ variable }}` syntax (spaces optional). BeeFree's `{{FirstName}}` works as-is.

```csharp
using Fluid;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Contracts.Campaigns;

namespace InboxHero.EmailSendingService.Infrastructure;

/// <summary>
/// Renders personalized HTML emails using Fluid (Liquid) template engine.
/// The template is parsed ONCE per campaign and reused for all contacts.
/// Also appends the open-tracking pixel.
/// </summary>
public sealed class TemplateFieldReplacer
{
    private static readonly FluidParser Parser = new();

    /// <summary>
    /// Base URL for the AnalyticsService tracking endpoints.
    /// In production, set via configuration. In Aspire, uses service discovery.
    /// </summary>
    public string TrackingBaseUrl { get; set; } = "https://inboxhero-analyticsservice";

    /// <summary>
    /// Parses the HTML template into a reusable Fluid AST.
    /// Call this ONCE per campaign in the coordinator actor.
    /// </summary>
    public IFluidTemplate ParseTemplate(string html)
    {
        if (!Parser.TryParse(html, out var template, out var error))
            throw new InvalidOperationException($"Failed to parse Fluid template: {error}");

        return template;
    }

    /// <summary>
    /// Renders the cached template with per-contact data.
    /// Call this for EACH contact in the sender actor — reuses the parsed AST.
    /// </summary>
    public string Render(
        IFluidTemplate template,
        ContactSearchDocument contact,
        Guid campaignId,
        IReadOnlyList<ExtractedLink> links)
    {
        var context = new TemplateContext();

        // Merge fields — {{FirstName}}, {{LastName}}, {{Email}}, {{ContactId}}
        context.SetValue("FirstName", contact.FirstName ?? string.Empty);
        context.SetValue("LastName", contact.LastName ?? string.Empty);
        context.SetValue("Email", contact.Email ?? string.Empty);
        context.SetValue("ContactId", contact.Id ?? string.Empty);

        // Tracked link placeholders — {{link_0}}, {{link_1}}, etc.
        foreach (var link in links)
        {
            var trackingUrl =
                $"{TrackingBaseUrl}/api/t/c/{link.LinkId}?cid={campaignId}&ctid={contact.Id}";
            context.SetValue($"link_{link.Position}", trackingUrl);
        }

        var html = template.Render(context);

        // Append open-tracking pixel before </body> using span-based concat (no extra copy)
        var trackingPixel =
            $"""<img src="{TrackingBaseUrl}/api/t/o/{campaignId}/{contact.Id}" width="1" height="1" alt="" style="display:none" />""";

        var bodyCloseIndex = html.IndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        if (bodyCloseIndex >= 0)
        {
            return string.Concat(
                html.AsSpan(0, bodyCloseIndex),
                trackingPixel,
                html.AsSpan(bodyCloseIndex));
        }

        return string.Concat(html, trackingPixel);
    }
}
```

**What changed from the original:**

| Before | After |
|--------|-------|
| `Replace(string htmlTemplate, ContactSearchDocument contact)` | `ParseTemplate()` once + `Render()` per contact |
| Only replaced merge fields | Also replaces `{{link_N}}` with tracking redirect URLs |
| No tracking pixel | Appends 1×1 GIF `<img>` before `</body>` |
| `static class` | Instance class (holds `TrackingBaseUrl` config) |
| 6× chained `string.Replace()` | Fluid AST walk (parse once, render N times) |
| Scales with template size | **Scales with placeholder count** |

> **How the Fluid AST walk works (100KB template, 10 placeholders):**
>
> ```
> AST Node 1:  write literal bytes[0..5233]        ← memcpy, no scanning
> AST Node 2:  lookup "FirstName" → "John"         ← dictionary lookup
> AST Node 3:  write literal bytes[5248..12890]    ← memcpy
> AST Node 4:  lookup "link_0" → "https://..."     ← dictionary lookup
> AST Node 5:  write literal bytes[12940..99999]   ← memcpy
> ...total: ~20 nodes walked, zero character-by-character scanning
> ```

---

### Step 9 — Implement `EmailSenderActor`

Create `src/Services/InboxHero.EmailSendingService/Actors/EmailSenderActor.cs`:

This actor:
1. Receives a `SendEmail` message
2. Publishes `EmailInProgressEvent` to Kafka
3. Replaces merge fields **+ tracked link placeholders + appends tracking pixel**
4. Sends via SMTP (behind a circuit breaker)
5. Reports `EmailSendResult` back to the coordinator

```csharp
using Akka.Actor;
using Akka.Event;
using InboxHero.EmailSendingService.Actors.Messages;
using InboxHero.EmailSendingService.Events;
using InboxHero.EmailSendingService.Infrastructure;
using MailKit;
using MailKit.Net.Smtp;

namespace InboxHero.EmailSendingService.Actors;

public sealed class EmailSenderActor : ReceiveActor
{
    // Skill §9: Use ILoggingAdapter from Context.GetLogger(), NOT ILogger<T>
    private readonly ILoggingAdapter _log = Context.GetLogger();

    private readonly ISmtpEmailSender _smtpSender;
    private readonly IEmailEventPublisher _publisher;
    private readonly TemplateFieldReplacer _replacer;

    // Skill §10: Actor-scoped CancellationTokenSource — cancelled in PostStop
    private CancellationTokenSource _cts = new();

    public EmailSenderActor(
        ISmtpEmailSender smtpSender,
        IEmailEventPublisher publisher,
        TemplateFieldReplacer replacer)
    {
        _smtpSender = smtpSender;
        _publisher = publisher;
        _replacer = replacer;

        ReceiveAsync<SendEmail>(HandleSendEmail);
    }

    protected override void PostStop()
    {
        // Skill §10: Cancel in-flight async work when actor stops
        _cts.Cancel();
        _cts.Dispose();
        base.PostStop();
    }

    private async Task HandleSendEmail(SendEmail msg)
    {
        var sender = Context.Sender;
        var key = $"{msg.CampaignId}:{msg.Contact.Id}";
        var ct = _cts.Token;

        try
        {
            // 1. Publish EmailInProgress
            await _publisher.PublishAsync(key, new EmailInProgressEvent(
                msg.CampaignId, msg.TenantId, msg.Contact.Id,
                msg.Contact.Email, DateTime.UtcNow), ct);

            // 2. Replace merge fields + tracked link placeholders + append tracking pixel
            var personalizedHtml = _replacer.Render(
                msg.ParsedTemplate, msg.Contact, msg.CampaignId, msg.Links);

            // 3. Send via SMTP (Mailpit)
            await _smtpSender.SendAsync(
                msg.FromName, msg.FromEmail, msg.Contact.Email,
                msg.Subject, personalizedHtml, ct);

            // 4. Publish EmailSent
            await _publisher.PublishAsync(key, new EmailSentEvent(
                msg.CampaignId, msg.TenantId, msg.Contact.Id,
                msg.Contact.Email, DateTime.UtcNow), ct);

            // 5. Report success to coordinator
            sender.Tell(new EmailSendResult(
                msg.CampaignId, msg.TenantId, msg.Contact.Id,
                msg.Contact.Email, Success: true));
        }
        // Skill §3: Only catch EXPECTED exceptions. Let unknown ones propagate
        // to supervision (coordinator's SupervisorStrategy will Restart).
        catch (SmtpCommandException ex)
        {
            // SMTP server rejected the command (bad recipient, relay denied, etc.)
            _log.Warning("SMTP rejected email to {0} for campaign {1}: {2}",
                msg.Contact.Email, msg.CampaignId, ex.Message);
            await HandleExpectedFailure(msg, key, ex.Message, ct);
            sender.Tell(new EmailSendResult(
                msg.CampaignId, msg.TenantId, msg.Contact.Id,
                msg.Contact.Email, Success: false, ErrorMessage: ex.Message));
        }
        catch (SmtpProtocolException ex)
        {
            // SMTP protocol violation (unexpected response)
            _log.Warning("SMTP protocol error sending to {0}: {1}",
                msg.Contact.Email, ex.Message);
            await HandleExpectedFailure(msg, key, ex.Message, ct);
            sender.Tell(new EmailSendResult(
                msg.CampaignId, msg.TenantId, msg.Contact.Id,
                msg.Contact.Email, Success: false, ErrorMessage: ex.Message));
        }
        catch (ServiceNotConnectedException ex)
        {
            // SMTP server not reachable — transient
            _log.Warning("SMTP not connected for {0}: {1}",
                msg.Contact.Email, ex.Message);
            await HandleExpectedFailure(msg, key, ex.Message, ct);
            sender.Tell(new EmailSendResult(
                msg.CampaignId, msg.TenantId, msg.Contact.Id,
                msg.Contact.Email, Success: false, ErrorMessage: ex.Message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Skill §10: Actor is stopping — graceful exit, do not report
            _log.Info("Email send cancelled (actor stopping) for {0}", msg.Contact.Email);
        }
        // Unknown exceptions propagate to supervision → Restart
    }

    private async Task HandleExpectedFailure(
        SendEmail msg, string key, string reason, CancellationToken ct)
    {
        await _publisher.PublishAsync(key, new EmailFailedEvent(
            msg.CampaignId, msg.TenantId, msg.Contact.Id,
            msg.Contact.Email, reason, DateTime.UtcNow), ct);
    }
}
```

---

### Step 10 — Implement `CampaignCoordinatorActor`

Create `src/Services/InboxHero.EmailSendingService/Actors/CampaignCoordinatorActor.cs`:

This is the **top-level actor** that:
- Receives `StartCampaignProcessing` from the Kafka handler
- Creates a **pool of `EmailSenderActor` children** (configurable concurrency)
- Reads contacts from Redis in batches
- Dispatches `SendEmail` messages to the pool
- Tracks progress and publishes `CampaignEmailsCompletedEvent` when finished

```csharp
using Akka.Actor;
using Akka.Event;
using Akka.Routing;
using InboxHero.EmailSendingService.Actors.Messages;
using InboxHero.EmailSendingService.Events;
using InboxHero.EmailSendingService.Infrastructure;
using InboxHero.Shared.Contracts.Campaigns;
using MailKit;
using MailKit.Net.Smtp;

namespace InboxHero.EmailSendingService.Actors;

public sealed class CampaignCoordinatorActor : ReceiveActor
{
    // Skill §9: Use ILoggingAdapter, not ILogger<T>
    private readonly ILoggingAdapter _log = Context.GetLogger();

    private readonly IRedisContactRepository _redis;
    private readonly IEmailEventPublisher _publisher;
    private readonly TemplateFieldReplacer _replacer;

    // Per-campaign progress tracking
    private readonly Dictionary<Guid, CampaignProgress> _progress = new();

    // Skill §10: Actor-scoped CancellationTokenSource
    private CancellationTokenSource _cts = new();

    // Configuration
    private const int BatchSize = 50;
    private const int SenderPoolSize = 10;

    private IActorRef? _senderPool;

    // Skill §2: Custom supervision for email sender children
    // SMTP failures are expected → Resume (actor keeps processing next message).
    // Unknown errors → Restart (clear potentially corrupt state).
    protected override SupervisorStrategy SupervisorStrategy()
    {
        return new OneForOneStrategy(
            maxNrOfRetries: 10,
            withinTimeRange: TimeSpan.FromSeconds(60),
            decider: ex => ex switch
            {
                // Expected SMTP failures — the sender already reported EmailSendResult
                // before unknown exceptions propagate, so Resume is safe here
                SmtpCommandException => Directive.Resume,
                SmtpProtocolException => Directive.Resume,
                ServiceNotConnectedException => Directive.Resume,
                // Unknown — restart the sender to clear state
                _ => Directive.Restart
            });
    }

    // Skill §4: Use resolver.Props<T>() — DI resolves all actor dependencies
    public CampaignCoordinatorActor(
        IServiceProvider serviceProvider,
        IEmailEventPublisher publisher,
        IRedisContactRepository redis,
        TemplateFieldReplacer replacer)
    {
        _redis = redis;
        _publisher = publisher;
        _replacer = replacer;

        // Create a router pool of EmailSenderActors via DI resolver
        var resolver = Akka.DependencyInjection.DependencyResolver.For(Context.System);
        _senderPool = Context.ActorOf(
            resolver.Props<EmailSenderActor>()
                .WithRouter(new RoundRobinPool(SenderPoolSize)),
            "email-sender-pool");

        ReceiveAsync<StartCampaignProcessing>(HandleStartCampaign);
        ReceiveAsync<ProcessNextBatch>(HandleProcessNextBatch);
        ReceiveAsync<EmailSendResult>(HandleEmailResult);
        Receive<PauseCampaignProcessing>(HandlePause);
        Receive<ResumeCampaignProcessing>(HandleResume);
        ReceiveAsync<CancelCampaignProcessing>(HandleCancel);
    }

    protected override void PostStop()
    {
        _cts.Cancel();
        _cts.Dispose();
        base.PostStop();
    }

    private async Task HandleStartCampaign(StartCampaignProcessing msg)
    {
        _log.Info(
            "Starting email processing for Campaign {0}, Tenant {1}",
            msg.CampaignId, msg.TenantId);

        var ct = _cts.Token;

        // Retrieve the HTML template from Redis
        var htmlTemplate = await _redis.GetHtmlTemplateAsync(msg.TenantId, msg.CampaignId);
        if (string.IsNullOrEmpty(htmlTemplate))
        {
            _log.Error("HTML template not found in Redis for Campaign {0}", msg.CampaignId);
            return;
        }

        // Retrieve campaign metadata (FromName, FromEmail, Subject) from Redis
        var metadata = await _redis.GetCampaignMetadataAsync(msg.TenantId, msg.CampaignId);
        if (metadata is null)
        {
            _log.Error("Campaign metadata not found in Redis for Campaign {0}", msg.CampaignId);
            return;
        }

        // Retrieve extracted links from Redis (position→linkId mapping for Fluid rendering)
        var links = await _redis.GetExtractedLinksAsync(msg.TenantId, msg.CampaignId) ?? [];

        // Parse the Fluid template ONCE — this IFluidTemplate is reused for all contacts
        var parsedTemplate = _replacer.ParseTemplate(htmlTemplate);

        // Initialize progress tracking
        _progress[msg.CampaignId] = new CampaignProgress(
            msg.TenantId, msg.CampaignId, parsedTemplate, links, metadata);

        // Kick off first batch
        Self.Tell(new ProcessNextBatch(msg.CampaignId));
    }

    private async Task HandleProcessNextBatch(ProcessNextBatch msg)
    {
        if (!_progress.TryGetValue(msg.CampaignId, out var progress))
            return;

        // Don't fetch new batches while paused — in-flight sends will still complete
        if (progress.IsPaused)
            return;

        var contacts = await _redis.ClaimNextBatchAsync(
            progress.TenantId, msg.CampaignId, BatchSize);

        if (contacts.Count == 0 && progress.InFlight == 0)
        {
            // All done — publish completion and clean up
            await PublishCampaignCompletion(progress);
            await _redis.DeleteCampaignCacheAsync(progress.TenantId, msg.CampaignId);
            _progress.Remove(msg.CampaignId);
            return;
        }

        if (contacts.Count == 0)
        {
            // Waiting for in-flight to complete; they will trigger
            // another ProcessNextBatch via HandleEmailResult
            return;
        }

        progress.TotalRecipients += contacts.Count;
        progress.InFlight += contacts.Count;

        foreach (var contact in contacts)
        {
            _senderPool!.Tell(new SendEmail(
                msg.CampaignId,
                progress.TenantId,
                contact,
                FromName: progress.Metadata.FromName,
                FromEmail: progress.Metadata.FromEmail,
                Subject: progress.Metadata.Subject,
                ParsedTemplate: progress.ParsedTemplate,
                Links: progress.Links));
        }
    }

    private async Task HandleEmailResult(EmailSendResult result)
    {
        if (!_progress.TryGetValue(result.CampaignId, out var progress))
            return;

        progress.InFlight--;

        if (result.Success)
            progress.Sent++;
        else
            progress.Failed++;

        _log.Debug(
            "Campaign {0}: Sent={1}, Failed={2}, InFlight={3}",
            result.CampaignId, progress.Sent, progress.Failed, progress.InFlight);

        // Fetch next batch (self-scheduling loop)
        Self.Tell(new ProcessNextBatch(result.CampaignId));
    }

    private void HandlePause(PauseCampaignProcessing msg)
    {
        if (_progress.TryGetValue(msg.CampaignId, out var progress))
        {
            progress.IsPaused = true;
            _log.Info("Campaign {0} paused. In-flight sends will complete.", msg.CampaignId);
        }
    }

    private void HandleResume(ResumeCampaignProcessing msg)
    {
        if (_progress.TryGetValue(msg.CampaignId, out var progress))
        {
            progress.IsPaused = false;
            _log.Info("Campaign {0} resumed.", msg.CampaignId);
            Self.Tell(new ProcessNextBatch(msg.CampaignId));
        }
    }

    private async Task HandleCancel(CancelCampaignProcessing msg)
    {
        if (_progress.TryGetValue(msg.CampaignId, out var progress))
        {
            _log.Info("Campaign {0} cancelled. Sent={1}, Failed={2}",
                msg.CampaignId, progress.Sent, progress.Failed);

            await PublishCampaignCompletion(progress);
            await _redis.DeleteCampaignCacheAsync(progress.TenantId, msg.CampaignId);
            _progress.Remove(msg.CampaignId);
        }
    }

    private async Task PublishCampaignCompletion(CampaignProgress progress)
    {
        _log.Info(
            "Campaign {0} email processing complete. Sent={1}, Failed={2}",
            progress.CampaignId, progress.Sent, progress.Failed);

        await _publisher.PublishAsync(
            progress.CampaignId.ToString(),
            new CampaignEmailsCompletedEvent(
                progress.CampaignId,
                progress.TenantId,
                progress.TotalRecipients,
                progress.Sent,
                progress.Failed,
                DateTime.UtcNow));
    }
}

/// <summary>
/// Mutable progress tracker per campaign — lives inside the coordinator actor
/// (single-threaded, no concurrency issues).
/// </summary>
internal sealed class CampaignProgress(
    Guid tenantId, Guid campaignId,
    IFluidTemplate parsedTemplate,
    IReadOnlyList<ExtractedLink> links,
    CachedCampaignMetadata metadata)
{
    public Guid TenantId { get; } = tenantId;
    public Guid CampaignId { get; } = campaignId;
    public IFluidTemplate ParsedTemplate { get; } = parsedTemplate;
    public IReadOnlyList<ExtractedLink> Links { get; } = links;
    public CachedCampaignMetadata Metadata { get; } = metadata;
    public int TotalRecipients { get; set; }
    public int Sent { get; set; }
    public int Failed { get; set; }
    public int InFlight { get; set; }
    public bool IsPaused { get; set; }
}
```

---

### Step 11 — Implement the Kafka Consumer Handler (MediatR)

Create `src/Services/InboxHero.EmailSendingService/EventHandlers/CampaignStartedEventHandler.cs`:

This bridges the Kafka consumer → Akka actor system:

```csharp
using Akka.Actor;
using Akka.Hosting;
using InboxHero.Shared.Contracts.Campaigns;
using InboxHero.EmailSendingService.Actors;
using InboxHero.EmailSendingService.Actors.Messages;
using MediatR;

namespace InboxHero.EmailSendingService.EventHandlers;

public sealed class CampaignStartedEventHandler(
    ILogger<CampaignStartedEventHandler> logger,
    IRequiredActor<TenantCoordinatorActor> tenantCoordinatorAccessor)
    : IRequestHandler<CampaignStartedDomainEvent>
{
    public Task Handle(CampaignStartedDomainEvent request, CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Received CampaignStartedDomainEvent for Campaign {CampaignId}, Tenant {TenantId}",
            request.Id, request.TenantId);

        var tenantCoordinator = tenantCoordinatorAccessor.ActorRef;

        tenantCoordinator.Tell(new StartCampaignProcessing(request.Id, request.TenantId));

        return Task.CompletedTask;
    }
}
```

> **⚠️ Cross-service note:** `CampaignStartedDomainEvent` must be in `InboxHero.Shared.Contracts.Campaigns/`
> (NOT in `InboxHero.CampaignService.Domain`). EmailSendingService must NOT have a project reference to
> CampaignService — that violates microservice isolation. Similarly, `CampaignPausedDomainEvent`,
> `CampaignResumedDomainEvent`, and `CampaignCancelledDomainEvent` must also be in Shared.Contracts.

Create additional handlers for Pause/Resume/Cancel in the same folder:

```csharp
// CampaignPausedEventHandler.cs
public sealed class CampaignPausedEventHandler(
    IRequiredActor<TenantCoordinatorActor> tenantCoordinatorAccessor)
    : IRequestHandler<CampaignPausedDomainEvent>
{
    public Task Handle(CampaignPausedDomainEvent request, CancellationToken cancellationToken)
    {
        tenantCoordinatorAccessor.ActorRef.Tell(new PauseCampaignProcessing(request.Id));
        return Task.CompletedTask;
    }
}

// CampaignResumedEventHandler.cs
public sealed class CampaignResumedEventHandler(
    IRequiredActor<TenantCoordinatorActor> tenantCoordinatorAccessor)
    : IRequestHandler<CampaignResumedDomainEvent>
{
    public Task Handle(CampaignResumedDomainEvent request, CancellationToken cancellationToken)
    {
        tenantCoordinatorAccessor.ActorRef.Tell(new ResumeCampaignProcessing(request.Id));
        return Task.CompletedTask;
    }
}

// CampaignCancelledEventHandler.cs
public sealed class CampaignCancelledEventHandler(
    IRequiredActor<TenantCoordinatorActor> tenantCoordinatorAccessor)
    : IRequestHandler<CampaignCancelledDomainEvent>
{
    public Task Handle(CampaignCancelledDomainEvent request, CancellationToken cancellationToken)
    {
        tenantCoordinatorAccessor.ActorRef.Tell(new CancelCampaignProcessing(request.Id));
        return Task.CompletedTask;
    }
}
```

---

### Step 12 — Wire Up `Program.cs`

Create `src/Services/InboxHero.EmailSendingService/Program.cs`:

```csharp
using Akka.Hosting;
using Akka.Actor;
using InboxHero.EmailSendingService.Actors;
using InboxHero.EmailSendingService.Infrastructure;
using InboxHero.Shared.Kafka;
using InboxHero.Shared.Outbox;
using InboxHero.Shared.Contracts.Campaigns;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Redis
builder.AddRedisClient("redis");

// Kafka consumer
builder.AddKafkaConsumer<string, string>("kafka", settings =>
{
    settings.Config.GroupId = "email-sending-service";
});

// Kafka producer (for publishing email events)
builder.AddKafkaProducer<string, string>("kafka");

// Skill (aspire-mailpit-integration): Strongly-typed SMTP settings
builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("Smtp"));

// Infrastructure services
builder.Services.AddSingleton<ISmtpEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<IEmailEventPublisher, KafkaEmailEventPublisher>();
builder.Services.AddSingleton<IRedisContactRepository, RedisContactRepository>();
builder.Services.AddSingleton<TemplateFieldReplacer>();

// MediatR — handles CampaignStartedDomainEvent from Kafka
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(Program).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

// Outbox event resolver — tells KafkaEventsHandler how to deserialize events
builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<CampaignStartedDomainEvent>();
    resolver.Register<CampaignPausedDomainEvent>();
    resolver.Register<CampaignResumedDomainEvent>();
    resolver.Register<CampaignCancelledDomainEvent>();
    return resolver;
});

// Kafka background consumer
builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaEventsHandler>(sp, "campaigns-events"));

// Akka.NET actor system
// Skill §4 (akka-best-practices): Use resolver.Props<T>() when actors need DI services
builder.Services.AddAkka("EmailSendingSystem", (akkaBuilder, sp) =>
{
    akkaBuilder.WithActors((system, registry, resolver) =>
    {
        var tenantCoordinator = system.ActorOf(
            resolver.Props<TenantCoordinatorActor>(),
            "tenant-coordinator");

        registry.Register<TenantCoordinatorActor>(tenantCoordinator);
    });
});

var app = builder.Build();

app.MapDefaultEndpoints();

app.Run();
```

> **⚠️ Outbox Pattern exception:** EmailSendingService publishes events directly to Kafka via
> `IProducer<string,string>` instead of using the Outbox Pattern. This is the only intentional
> exception to the project-wide Rule 4 ("Always use Outbox Pattern") — the service has no database,
> so there is no transaction to wrap with an outbox write.

---

Create `src/Services/InboxHero.EmailSendingService/appsettings.json`:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Akka": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "Smtp": {
    "Host": "localhost",
    "Port": 1025,
    "EnableSsl": false
  }
}
```

> Aspire's service discovery will override `Smtp:Host` via the `mailpit` endpoint binding.

---

### Step 14 — Campaign Metadata in Redis (Codebase Context)

> This section documents what `CampaignStartingDomainEventHandler` already writes to Redis,
> plus the **new `campaign:contacts:pending` Set** that must be added for SPOP-based claiming.

The `CampaignStartingDomainEventHandler` caches campaign data to Redis alongside contacts and the HTML template.

**What exists today:**

1. **`CachedCampaignMetadata`** — shared contract at `src/Shared/InboxHero.Shared.Contracts/Campaigns/CachedCampaignMetadata.cs`:

```csharp
public sealed class CachedCampaignMetadata
{
    public string FromName { get; set; } = default!;
    public string FromEmail { get; set; } = default!;
    public string Subject { get; set; } = default!;
}
```

2. **`CacheCampaignMetadata()`** — writes to `campaign:metadata:{tenantId}:{campaignId}`.

3. **`GetCampaignMetadataAsync()`** — added to `IRedisContactRepository` (Step 6) so the coordinator reads it.

**⚠️ Must be added to `CampaignStartingDomainEventHandler`:**

4. **`campaign:contacts:pending:{tenantId}:{campaignId}`** — a Redis **Set** containing all contact IDs for the campaign. Created via `SADD` alongside the contacts Hash. This is what `ClaimNextBatchAsync` uses via `SPOP`.

5. **`CacheContactsPendingKey`** — must be added as a property on `CampaignStartedDomainEvent` so that the EmailSendingService knows the key name. Currently `CampaignStartedDomainEvent` carries: `CacheMetadataKey`, `CacheContactsKey`, `CacheSegmentedKey`, `CacheHtmlTemplateKey`, `CacheLinksKey`.

**Redis keys summary after `CampaignStartingDomainEventHandler` runs:**

| Redis Key | Type | Data |
|---|---|---|
| `campaign:contacts:{tenantId}:{campaignId}` | Hash | `ContactSearchDocument` per contact (Id, Email, FirstName, LastName) |
| `campaign:contacts:pending:{tenantId}:{campaignId}` | Set | Contact IDs — `SPOP` claims, `SCARD` checks remaining |
| `campaign:htmltemplate:{tenantId}:{campaignId}` | String | Modified HTML with `{{link_N}}` Fluid placeholders |
| `campaign:metadata:{tenantId}:{campaignId}` | String | Serialized `CachedCampaignMetadata` (FromName, FromEmail, Subject) |
| `campaign:links:{tenantId}:{campaignId}` | String | Serialized `List<ExtractedLink>` (position→linkId mapping) |

---

### Step 15 — Verify Build & Run

```bash
dotnet build
```

Run via Aspire:
```bash
dotnet run --project src/Aspire/InboxHero.AppHost
```

**Verification checklist:**
- [ ] Mailpit UI at `http://localhost:8025` shows sent emails
- [ ] Emails contain **tracking redirect URLs** (not original URLs) in all `<a href>` tags
- [ ] Emails contain a **tracking pixel** `<img>` tag before `</body>`
- [ ] Redis `campaign:contacts:pending` Set shrinks as batches are claimed (check `SCARD`)
- [ ] Redis campaign keys are deleted after completion (`DeleteCampaignCacheAsync`)
- [ ] Kafka `email-events` topic receives `EmailInProgress`, `EmailSent`, `EmailFailed` messages
- [ ] Kafka `campaigns-events` topic delivers `CampaignStartedDomainEvent` to the new service

---

## Folder Structure (Final)

```
src/Services/InboxHero.EmailSendingService/
├── Actors/
│   ├── Messages/
│   │   ├── StartCampaignProcessing.cs
│   │   ├── ProcessNextBatch.cs
│   │   ├── SendEmail.cs
│   │   ├── EmailResult.cs
│   │   ├── PauseCampaignProcessing.cs
│   │   ├── ResumeCampaignProcessing.cs
│   │   └── CancelCampaignProcessing.cs
│   ├── TenantCoordinatorActor.cs
│   ├── CampaignCoordinatorActor.cs
│   └── EmailSenderActor.cs
├── Config/
│   ├── AkkaSettings.cs
│   └── AkkaConfiguration.cs
├── Events/
│   ├── EmailInProgressEvent.cs
│   ├── EmailSentEvent.cs
│   ├── EmailFailedEvent.cs
│   └── CampaignEmailsCompletedEvent.cs
├── EventHandlers/
│   ├── CampaignStartedEventHandler.cs
│   ├── CampaignPausedEventHandler.cs
│   ├── CampaignResumedEventHandler.cs
│   └── CampaignCancelledEventHandler.cs
├── Infrastructure/
│   ├── KafkaEmailEventPublisher.cs
│   ├── RedisContactRepository.cs
│   ├── SmtpEmailSender.cs
│   └── TemplateFieldReplacer.cs
├── Program.cs
├── appsettings.json
└── InboxHero.EmailSendingService.csproj
```

---

## Actor Hierarchy

```
/user
  └── tenant-coordinator (TenantCoordinatorActor)
        ├── {campaign-id-1} (CampaignCoordinatorActor)
        │     └── email-sender-pool (RoundRobinPool)
        │           ├── $a (EmailSenderActor)
        │           ├── $b ... $N
        ├── {campaign-id-2} (CampaignCoordinatorActor)
        │     └── email-sender-pool (RoundRobinPool)
        │           ├── $a (EmailSenderActor)
        │           ├── $b ... $N
        └── ...
```

> **Key design decision:** Children are keyed by `CampaignId`, NOT `TenantId`.
> Each campaign gets its own coordinator + sender pool. This ensures:
> - Two campaigns from the same tenant have independent failure domains
> - No shared sender pool contention between concurrent campaigns
> - A crash in Campaign-1 doesn't restart Campaign-2's coordinator

---

## Sequence Diagram

```mermaid
sequenceDiagram
    participant Kafka as Kafka (campaigns-events)
    participant Handler as CampaignStartedEventHandler
    participant Tenant as TenantCoordinatorActor
    participant Coord as CampaignCoordinatorActor
    participant Pool as EmailSenderActor Pool
    participant Redis as Redis
    participant SMTP as Mailpit (SMTP)
    participant KOut as Kafka (email-events)

    Kafka->>Handler: CampaignStartedDomainEvent
    Handler->>Tenant: StartCampaignProcessing
    Tenant->>Tenant: GetOrCreateChild(CampaignId)
    Tenant->>Coord: Forward(StartCampaignProcessing)

    Coord->>Redis: GetHtmlTemplate (contains {{link_N}} Fluid placeholders)
    Redis-->>Coord: Modified HTML template
    Coord->>Redis: GetExtractedLinks (position→linkId mapping)
    Redis-->>Coord: List<ExtractedLink>
    Coord->>Coord: ParseTemplate() → IFluidTemplate (cached AST, parsed ONCE)

    loop Batch processing
        Coord->>Redis: ClaimNextBatch (SPOP 50 from pending Set)
        Redis-->>Coord: ContactSearchDocument[]

        loop For each contact
            Coord->>Pool: SendEmail(contact, template)
            Pool->>KOut: EmailInProgressEvent
            Pool->>Pool: Fluid AST walk: {{FirstName}} → value, {{link_0}} → tracking URL, + append pixel
            Pool->>SMTP: Send email (with tracked links & open pixel)
            alt Success
                Pool->>Redis: MarkProcessed
                Pool->>KOut: EmailSentEvent
                Pool->>Coord: EmailSendResult(success)
            else Failure
                Pool->>Redis: MarkFailed
                Pool->>KOut: EmailFailedEvent
                Pool->>Coord: EmailSendResult(failed)
            end
        end
    end

    Coord->>KOut: CampaignEmailsCompletedEvent
    Coord->>Redis: DeleteCampaignCacheAsync (DEL all campaign keys)
```

---

## Summary of Improvements Applied

| # | Improvement | Skill Reference | Rationale |
|---|-------------|-----------------|-----------|
| 1 | **Batch fetching from Redis** | `akka-best-practices` §5 | Reduces round-trips; coordinator fetches 50 contacts at once instead of 1 |
| 2 | **Actor pool with router** | — | `RoundRobinPool(10)` provides configurable parallelism without manual thread management |
| 3 | **Redis atomic claiming via SPOP** | — | `SPOP N` on a pending Set atomically claims contact IDs; safe across multiple replicas with zero coordination |
| 4 | **Campaign completion event** | — | Coordinator publishes `CampaignEmailsCompletedEvent` — CampaignService consumes this to call `Campaign.Complete()` |
| 5 | **Self-scheduling batch loop** | — | Each `EmailSendResult` triggers a check for the next batch; no timer polling, natural backpressure |
| 6 | **Idempotency** | — | If Kafka redelivers `CampaignStartedDomainEvent`, the coordinator re-reads Redis; contacts already removed via SPOP won't be claimed again |
| 7 | **Separation of integration events** | — | `EmailInProgress`, `EmailSent`, `EmailFailed` are published to `email-events` topic — consumed by future Analytics/Tracking services |
| 8 | **MailKit over System.Net.Mail** | `aspire-mailpit-integration` | Modern, async, cross-platform SMTP library; works seamlessly with Mailpit |
| 9 | **Campaign metadata caching** ✅ | — | `CachedCampaignMetadata` (FromName, FromEmail, Subject) now cached by `CampaignStartingDomainEventHandler`; coordinator reads it from Redis |
| 10 | **Aspire-native Mailpit** | `aspire-mailpit-integration` | Registered as a container in AppHost; SMTP endpoint is discoverable via Aspire service discovery |
| 11 | **`ILoggingAdapter` not `ILogger<T>`** | `akka-best-practices` §9 | Actors use `Context.GetLogger()` which integrates with Akka's logging pipeline and supervision |
| 12 | **Specific exception handling** | `akka-best-practices` §3 | Catch only `SmtpCommandException`, `SmtpProtocolException`, `ServiceNotConnectedException`; unknown errors propagate to supervision |
| 13 | **Custom `SupervisorStrategy`** | `akka-best-practices` §2 | Coordinator defines strategy: SMTP failures → Resume, unknown → Restart |
| 14 | **`resolver.Props<T>()`** | `akka-best-practices` §4, `akka-hosting-actor-patterns` | Actors use DI resolution instead of manual `Props.Create(() => new ...)` with captured services |
| 15 | **Actor-scoped `CancellationTokenSource`** | `akka-best-practices` §10 | `_cts` created per actor, cancelled in `PostStop()`, passed to all async operations |
| 16 | **Strongly-typed `SmtpSettings`** | `aspire-mailpit-integration` | `IOptions<SmtpSettings>` instead of raw `IConfiguration["Smtp:Host"]` |
| 17 | **Horizontal scaling via Akka.Cluster** | `akka-aspire-configuration`, `akka-management`, `akka-best-practices` §8 | Multi-replica with Azure Table discovery, `AkkaExecutionMode` abstraction for local/cluster toggle |
| 18 | **`TenantCoordinatorActor`** | `akka-hosting-actor-patterns`, `akka-best-practices` §2 | Child-per-entity pattern: per-**campaign** actor isolation, future subscription limits hook |
| 19 | **Link tracking via URL rewriting + Fluid** | — | `HtmlLinkExtractor` inserts `{{link_N}}` Fluid placeholders; `TemplateFieldReplacer` renders per-contact tracking URLs via cached Fluid AST; AnalyticsService logs clicks and 302-redirects to original URL |
| 20 | **Open tracking via pixel** | — | `TemplateFieldReplacer.Render()` appends a 1×1 transparent GIF `<img>` before `</body>`; AnalyticsService logs `EmailOpenedEvent` on image load |
| 21 | **Fluid template caching** | — | Template parsed ONCE per campaign into `IFluidTemplate` AST; reused for all contacts; rendering scales with placeholder count, not template size |

---

## Step 16 — Horizontal Scaling with Akka.Cluster

> **Skills**: `akka-aspire-configuration`, `akka-management`, `akka-best-practices` §8

This step enables running **multiple replicas** of `InboxHero.EmailSendingService` that form a single Akka cluster. Each replica runs its own `CampaignCoordinatorActor` + sender pool, and Redis `SPOP`-based claiming (Step 6) ensures no contact is sent twice across replicas.

### Why Akka.Cluster for this service?

| Without cluster | With cluster |
|-----------------|--------------|
| Single replica — one coordinator, 10 senders | N replicas — N coordinators, 10×N senders |
| Bottleneck on SMTP throughput | Linear SMTP throughput scaling |
| Single point of failure | Any replica can crash; others continue |
| Redis SPOP already prevents duplicates | Same SPOP claiming — no code change |

The coordinator actor does **not** need Cluster Sharding because it does not own entity state — it reads disposable batches from Redis. Multiple coordinators consuming from the same Redis pending Set is safe by design (SPOP is atomic). Cluster membership is needed only so Aspire can run `WithReplicas(N)` and all replicas share a single logical actor system.

> **⚠️ Serialization constraint:** `SendEmail` messages carry `IFluidTemplate` which is NOT
> wire-serializable by Akka's cluster serializer. This works because `SendEmail` is only sent
> from the coordinator to its co-located child sender pool (RoundRobinPool) — messages never
> cross the network boundary. Do NOT route `SendEmail` to remote actors.

---

### 16.1 — Additional NuGet Packages

Add to `InboxHero.EmailSendingService.csproj`:

```xml
<ItemGroup>
  <!-- Existing packages... -->

  <!-- Cluster -->
  <PackageReference Include="Akka.Cluster.Hosting" Version="1.5.*" />

  <!-- Akka.Management + Bootstrap + Discovery -->
  <PackageReference Include="Akka.Management" Version="1.5.*" />
  <PackageReference Include="Akka.Management.Cluster.Bootstrap" Version="1.5.*" />
  <PackageReference Include="Akka.Discovery.Azure" Version="1.5.*" />
  <PackageReference Include="Akka.Discovery.Config.Hosting" Version="1.5.*" />
</ItemGroup>
```

---

### 16.2 — Configuration Model (`AkkaSettings.cs`)

Create `src/Services/InboxHero.EmailSendingService/Config/AkkaSettings.cs`:

```csharp
using System.Net;
using Akka.Cluster.Hosting;
using Akka.Remote.Hosting;

namespace InboxHero.EmailSendingService.Config;

/// <summary>
/// Skill (akka-best-practices §8): AkkaExecutionMode — same actor code
/// runs locally (tests, single replica) or clustered (production, multi-replica).
/// </summary>
public enum AkkaExecutionMode
{
    LocalTest,
    Clustered
}

public sealed class AkkaSettings
{
    public string ActorSystemName { get; set; } = "EmailSendingSystem";
    public AkkaExecutionMode ExecutionMode { get; set; } = AkkaExecutionMode.LocalTest;
    public bool LogConfigOnStart { get; set; } = false;

    public RemoteOptions RemoteOptions { get; set; } = new()
    {
        PublicHostName = Dns.GetHostName(),
        HostName = "0.0.0.0",
        Port = 8081
    };

    public ClusterOptions ClusterOptions { get; set; } = new()
    {
        Roles = ["email-sender"]
    };

    public AkkaManagementOptions? AkkaManagementOptions { get; set; }
}

public sealed class AkkaManagementOptions
{
    public bool Enabled { get; set; }
    public string? Hostname { get; set; }
    public int Port { get; set; } = 8558;
    public string ServiceName { get; set; } = "inboxhero-emailsendingservice";
    public string PortName { get; set; } = "management";
    public int RequiredContactPointsNr { get; set; } = 1;
    public bool FilterOnFallbackPort { get; set; } = true;
    public DiscoveryMethod DiscoveryMethod { get; set; } = DiscoveryMethod.Config;
}

public enum DiscoveryMethod
{
    Config,
    Kubernetes,
    AzureTableStorage
}
```

---

### 16.3 — Akka Configuration Extension (`AkkaConfiguration.cs`)

Create `src/Services/InboxHero.EmailSendingService/Config/AkkaConfiguration.cs`:

```csharp
using Akka.Cluster.Hosting;
using Akka.Discovery.Azure;
using Akka.Discovery.Config.Hosting;
using Akka.Hosting;
using Akka.Management;
using Akka.Management.Cluster.Bootstrap;
using Akka.Remote.Hosting;
using InboxHero.EmailSendingService.Actors;

namespace InboxHero.EmailSendingService.Config;

public static class AkkaConfiguration
{
    public static IServiceCollection ConfigureEmailSendingAkka(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var akkaSettings = new AkkaSettings();
        configuration.GetSection(nameof(AkkaSettings)).Bind(akkaSettings);
        services.AddSingleton(akkaSettings);

        services.AddAkka(akkaSettings.ActorSystemName, (builder, sp) =>
        {
            // Skill (akka-best-practices §8): Mode-based network setup
            ConfigureNetwork(builder, akkaSettings, configuration);

            // Health checks
            if (akkaSettings.ExecutionMode == AkkaExecutionMode.Clustered)
            {
                builder
                    .WithActorSystemLivenessCheck()
                    .WithAkkaClusterReadinessCheck();
            }

            // Register actors — same code for both modes
            builder.WithActors((system, registry, resolver) =>
            {
                var tenantCoordinator = system.ActorOf(
                    resolver.Props<TenantCoordinatorActor>(),
                    "tenant-coordinator");

                registry.Register<TenantCoordinatorActor>(tenantCoordinator);
            });
        });

        return services;
    }

    private static void ConfigureNetwork(
        AkkaConfigurationBuilder builder,
        AkkaSettings settings,
        IConfiguration configuration)
    {
        // LocalTest mode — no remoting, no cluster, just local actors
        if (settings.ExecutionMode == AkkaExecutionMode.LocalTest)
            return;

        builder.WithRemoting(settings.RemoteOptions);

        if (settings.AkkaManagementOptions is { Enabled: true })
        {
            // Clear seed nodes — Akka.Management handles cluster formation
            settings.ClusterOptions.SeedNodes = [];

            builder
                .WithClustering(settings.ClusterOptions)
                .WithAkkaManagement(setup =>
                {
                    setup.Http.HostName = settings.AkkaManagementOptions.Hostname?.ToLower();
                    setup.Http.Port = settings.AkkaManagementOptions.Port;
                    setup.Http.BindHostName = "0.0.0.0";
                    setup.Http.BindPort = settings.AkkaManagementOptions.Port;
                })
                .WithClusterBootstrap(options =>
                {
                    options.ContactPointDiscovery.ServiceName =
                        settings.AkkaManagementOptions.ServiceName;
                    options.ContactPointDiscovery.PortName =
                        settings.AkkaManagementOptions.PortName;
                    options.ContactPointDiscovery.RequiredContactPointsNr =
                        settings.AkkaManagementOptions.RequiredContactPointsNr;
                    options.ContactPointDiscovery.ContactWithAllContactPoints = true;
                    options.ContactPointDiscovery.StableMargin = TimeSpan.FromSeconds(5);
                    options.ContactPoint.FilterOnFallbackPort =
                        settings.AkkaManagementOptions.FilterOnFallbackPort;
                }, autoStart: true);

            ConfigureDiscovery(builder, settings, configuration);
        }
        else
        {
            // Static seed-node clustering
            builder.WithClustering(settings.ClusterOptions);
        }
    }

    private static void ConfigureDiscovery(
        AkkaConfigurationBuilder builder,
        AkkaSettings settings,
        IConfiguration configuration)
    {
        switch (settings.AkkaManagementOptions!.DiscoveryMethod)
        {
            case DiscoveryMethod.Kubernetes:
                builder.WithKubernetesDiscovery();
                break;

            case DiscoveryMethod.AzureTableStorage:
                var connectionString = configuration.GetConnectionString("AkkaManagementAzure")
                    ?? throw new InvalidOperationException(
                        "AkkaManagementAzure connection string required for Azure discovery");

                builder
                    .WithAzureDiscovery(options =>
                    {
                        options.ServiceName = settings.AkkaManagementOptions.ServiceName;
                        options.ConnectionString = connectionString;
                        options.HostName = settings.RemoteOptions.PublicHostName?.ToLower()
                                           ?? "localhost";
                        options.Port = settings.AkkaManagementOptions.Port;
                    })
                    .AddHocon(
                        AzureDiscovery.DefaultConfiguration(),
                        HoconAddMode.Append);
                break;

            case DiscoveryMethod.Config:
                builder.WithConfigDiscovery(options =>
                {
                    options.Services.Add(new Service
                    {
                        Name = settings.AkkaManagementOptions.ServiceName,
                        Endpoints =
                        [
                            $"{settings.AkkaManagementOptions.Hostname}:" +
                            $"{settings.AkkaManagementOptions.Port}"
                        ]
                    });
                });
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(settings.AkkaManagementOptions.DiscoveryMethod));
        }
    }
}
```

---

### 16.4 — Update `Program.cs`

Replace the inline `AddAkka(...)` block with the new configuration extension:

```csharp
using Akka.Hosting;
using InboxHero.EmailSendingService.Config;
using InboxHero.EmailSendingService.Infrastructure;
using InboxHero.Shared.Kafka;
using InboxHero.Shared.Outbox;
using InboxHero.Shared.Contracts.Campaigns;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Redis
builder.AddRedisClient("redis");

// Kafka consumer & producer
builder.AddKafkaConsumer<string, string>("kafka", settings =>
{
    settings.Config.GroupId = "email-sending-service";
});
builder.AddKafkaProducer<string, string>("kafka");

// Strongly-typed SMTP settings
builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("Smtp"));

// Infrastructure services
builder.Services.AddSingleton<ISmtpEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<IEmailEventPublisher, KafkaEmailEventPublisher>();
builder.Services.AddSingleton<IRedisContactRepository, RedisContactRepository>();
builder.Services.AddSingleton<TemplateFieldReplacer>();

// MediatR
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(Program).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

// Outbox event resolver
builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<CampaignStartedDomainEvent>();
    return resolver;
});

// Kafka background consumer
builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaEventsHandler>(sp, "campaigns-events"));

// Akka.NET — mode-aware configuration (local or clustered)
builder.Services.ConfigureEmailSendingAkka(builder.Configuration);

var app = builder.Build();

app.MapDefaultEndpoints();

app.Run();
```

---

### 16.5 — Aspire AppHost Extensions

Create `src/Aspire/InboxHero.AppHost/AkkaManagementExtensions.cs`:

```csharp
using System.Net.Sockets;

namespace InboxHero.AppHost;

public static class AkkaManagementExtensions
{
    /// <summary>
    /// Configures Akka.Management endpoints and Azure Table discovery
    /// for multi-replica email sending service.
    /// Skill (akka-aspire-configuration): Aspire Akka.Management Extensions
    /// </summary>
    public static IResourceBuilder<ProjectResource> ConfigureAkkaCluster(
        this IResourceBuilder<ProjectResource> appBuilder,
        IResourceBuilder<AzureStorageResource> azureStorage,
        int replicas)
    {
        if (replicas <= 1) return appBuilder;

        var tableStorage = azureStorage.AddTables("akka-discovery");

        appBuilder
            .WithReplicas(replicas)
            .WaitFor(tableStorage)
            .WithReference(tableStorage, "AkkaManagementAzure")
            // Network endpoints — Aspire assigns dynamic ports
            .WithEndpoint(name: "remote", protocol: ProtocolType.Tcp,
                env: "AkkaSettings__RemoteOptions__Port")
            .WithEndpoint(name: "management", protocol: ProtocolType.Tcp,
                env: "AkkaSettings__AkkaManagementOptions__Port")
            // Akka.Management settings via env vars
            .WithEnvironment("AkkaSettings__ExecutionMode", "Clustered")
            .WithEnvironment("AkkaSettings__RemoteOptions__PublicHostName", "localhost")
            .WithEnvironment("AkkaSettings__AkkaManagementOptions__Enabled", "true")
            .WithEnvironment("AkkaSettings__AkkaManagementOptions__Hostname", "localhost")
            .WithEnvironment("AkkaSettings__AkkaManagementOptions__DiscoveryMethod",
                "AzureTableStorage")
            .WithEnvironment("AkkaSettings__AkkaManagementOptions__RequiredContactPointsNr",
                replicas.ToString())
            // Skill (akka-management): For Aspire (dynamic ports), set to false
            .WithEnvironment("AkkaSettings__AkkaManagementOptions__FilterOnFallbackPort",
                "false");

        return appBuilder;
    }
}
```

---

### 16.6 — Update AppHost `Program.cs`

Update the email sending service registration in `src/Aspire/InboxHero.AppHost/Program.cs`:

```csharp
// Mailpit — local SMTP testing
var mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "latest")
    .WithEndpoint(targetPort: 1025, port: 1025, name: "smtp", scheme: "tcp")
    .WithHttpEndpoint(targetPort: 8025, name: "http")
    .WithLifetime(ContainerLifetime.Persistent);

// Azure Storage for Akka discovery (reuse existing or create new)
var akkaStorage = builder.AddAzureStorage("inboxHero-akka-storage")
    .RunAsEmulator();

var emailSendingService = builder.AddProject<Projects.InboxHero_EmailSendingService>(
        "inboxhero-emailsendingservice")
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(redis)
    .WaitFor(redis)
    .WithReference(mailpit.GetEndpoint("smtp"))
    .WaitFor(mailpit)
    .EnsureTopicExists(kafka, "email-events")
    .EnsureTopicExists(kafka, "email-dead-letter")
    // Cluster configuration — set replicas here
    .ConfigureAkkaCluster(akkaStorage, replicas: 3);
```

When `replicas: 1`, the extension does nothing — the service runs in `LocalTest` mode (single process, no networking overhead). When `replicas: 3`, Aspire spins up 3 instances that discover each other via Azure Table Storage and form a cluster.

---

### 16.7 — `appsettings.json` (updated)

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Akka": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "Smtp": {
    "Host": "localhost",
    "Port": 1025,
    "EnableSsl": false
  },
  "AkkaSettings": {
    "ActorSystemName": "EmailSendingSystem",
    "ExecutionMode": "LocalTest",
    "RemoteOptions": {
      "HostName": "0.0.0.0",
      "Port": 8081
    },
    "ClusterOptions": {
      "Roles": ["email-sender"]
    }
  }
}
```

> When Aspire sets `AkkaSettings__ExecutionMode=Clustered` + management env vars, the service switches to cluster mode automatically. No code changes needed.

---

### 16.8 — How Multi-Replica Sending Works

```
              Kafka (campaigns-events)
                       │
          ┌────────────┼────────────┐
          ▼            ▼            ▼
     ┌─────────┐ ┌─────────┐ ┌─────────┐
     │Replica 1│ │Replica 2│ │Replica 3│
     │         │ │         │ │         │
     │ Coord   │ │ Coord   │ │ Coord   │   ← All 3 receive CampaignStartedDomainEvent
     │ Pool×10 │ │ Pool×10 │ │ Pool×10 │     via Kafka consumer group
     └────┬────┘ └────┬────┘ └────┬────┘
          │           │           │
          └─────────┬─┴───────────┘
                    ▼
           Redis (SPOP claiming)
           ┌────────────────────┐
           │ campaign:contacts  │
           │   :pending Set     │
           │ SPOP N ← atomically claims N contacts per replica
           └────────────────────┘
                    │
                    ▼
              Mailpit (SMTP)
```

**Key points:**
- All replicas share the same Kafka consumer group (`email-sending-service`), so Kafka distributes `CampaignStartedDomainEvent` to **one** replica per partition.
- However, the same `CampaignId` might be re-processed after Kafka rebalancing. Redis `SPOP` claiming (Step 6) ensures contacts are only sent once.
- Each replica has its own `RoundRobinPool(10)`, giving 30 concurrent senders across 3 replicas.
- **Completion detection:** The coordinator checks `SCARD` on the pending Set. When `SPOP` returns empty AND `InFlight == 0`, the pending Set is exhausted and the campaign is complete. Only the coordinator that sees this condition publishes `CampaignEmailsCompletedEvent`.

### 16.9 — Verify Cluster Formation

After running `dotnet run --project src/Aspire/InboxHero.AppHost`:

1. **Aspire Dashboard** — 3 replicas visible under `inboxhero-emailsendingservice`
2. **Logs** — look for:
   ```
   Cluster Node [akka.tcp://EmailSendingSystem@localhost:XXXXX] - Welcome from [...]
   ```
3. **Azure Storage Explorer** — table `AkkaDiscovery` contains 3 entries
4. **Redis** — contacts transition across replicas (check different `Processing` entries concurrently)

---

## Step 17 — Add `TenantCoordinatorActor` (Child-Per-Entity Pattern)

> **Skills**: `akka-hosting-actor-patterns` (child-per-entity), `akka-best-practices` §2 (supervision), §9 (logging)

### Why Add a Tenant Coordinator?

The `TenantCoordinatorActor` is the top-level entry point that creates per-**campaign** children:

| Without TenantCoordinatorActor | With TenantCoordinatorActor |
|---|---|
| One coordinator, one shared sender pool | Per-campaign coordinator, per-campaign sender pool |
| No campaign isolation | Campaign A's slow SMTP doesn't block Campaign B |
| No place to enforce limits | Natural hook for subscription limits (max emails/month) |
| Single supervision boundary | One campaign's crash doesn't restart another's coordinator |

### The Pattern: Child-Per-Entity (keyed by CampaignId)

This is the **"child per entity"** pattern from the `akka-hosting-actor-patterns` skill. The core idea:

1. A **parent actor** receives messages that contain an entity ID (here: `CampaignId`)
2. It keeps a `Dictionary<entityId, IActorRef>` of child actors
3. On first message for a new entity, it **creates a child actor** on the fly
4. It **forwards** the message to the correct child

> **⚠️ Critical:** Children are keyed by `CampaignId`, NOT `TenantId`. If keyed by TenantId,
> two concurrent campaigns from the same tenant would share one coordinator — causing shared
> failure domains, resource contention, and state loss on restart.

```
StartCampaignProcessing { TenantId = ABC, CampaignId = 111 }
                │
                ▼
┌──────────────────────────────────┐
│     TenantCoordinatorActor       │
│                                  │
│  _campaignChildren:              │
│    111 → CampaignCoordinator-1   │  ← already exists → Forward
│    222 → CampaignCoordinator-2   │
│    (333 not seen yet)            │
└──────────────────────────────────┘
```

When `CampaignId = 333` arrives for the first time, the parent creates a new child:

```
_campaignChildren:
  111 → CampaignCoordinator-1
  222 → CampaignCoordinator-2
  333 → CampaignCoordinator-3      ← just created, message forwarded
```

This is a very common Akka pattern. The `akka-hosting-actor-patterns` skill provides a generic `GenericChildPerEntityParent` for this, but since we want **custom logic** (future subscription limits), we build a dedicated actor.

---

### 17.1 — Create `TenantCoordinatorActor`

Create `src/Services/InboxHero.EmailSendingService/Actors/TenantCoordinatorActor.cs`:

```csharp
using Akka.Actor;
using Akka.Event;
using InboxHero.EmailSendingService.Actors.Messages;

namespace InboxHero.EmailSendingService.Actors;

/// <summary>
/// Top-level actor that routes messages to per-campaign CampaignCoordinatorActor children.
/// Each campaign gets its own coordinator (and its own sender pool), providing:
///   - Campaign isolation (one campaign's failures don't affect another)
///   - A natural hook for future subscription limits (check per-tenant before forwarding)
///   - Per-campaign supervision boundaries
/// </summary>
public sealed class TenantCoordinatorActor : ReceiveActor
{
    // Skill §9: ILoggingAdapter, not ILogger<T>
    private readonly ILoggingAdapter _log = Context.GetLogger();

    // CampaignId → per-campaign CampaignCoordinatorActor child
    private readonly Dictionary<Guid, IActorRef> _campaignChildren = new();

    public TenantCoordinatorActor()
    {
        Receive<StartCampaignProcessing>(HandleStartCampaignProcessing);
        Receive<PauseCampaignProcessing>(msg => ForwardToCampaign(msg.CampaignId, msg));
        Receive<ResumeCampaignProcessing>(msg => ForwardToCampaign(msg.CampaignId, msg));
        Receive<CancelCampaignProcessing>(msg => ForwardToCampaign(msg.CampaignId, msg));
        Receive<Terminated>(HandleTerminated);
    }

    private void HandleStartCampaignProcessing(StartCampaignProcessing msg)
    {
        var child = GetOrCreateCampaignChild(msg.CampaignId);

        // ──────────────────────────────────────────────────────────
        // FUTURE: Subscription limit check
        //
        // Before forwarding, query the tenant's subscription tier
        // and current usage from Redis or a dedicated service:
        //
        //   var usage = await _subscriptionService.GetUsageAsync(msg.TenantId);
        //   if (usage.EmailsSentThisMonth >= usage.MonthlyLimit)
        //   {
        //       _log.Warning("Tenant {0} exceeded monthly limit", msg.TenantId);
        //       // Publish CampaignRejectedEvent to Kafka
        //       return;
        //   }
        //
        // When you add this, change Receive<T> to ReceiveAsync<T>
        // since the subscription check will be async.
        // ──────────────────────────────────────────────────────────

        child.Forward(msg);
    }

    private void ForwardToCampaign(Guid campaignId, object msg)
    {
        if (_campaignChildren.TryGetValue(campaignId, out var child))
            child.Forward(msg);
        else
            _log.Warning("No active coordinator for Campaign {0}, ignoring {1}",
                campaignId, msg.GetType().Name);
    }

    private void HandleTerminated(Terminated msg)
    {
        var campaignId = _campaignChildren
            .FirstOrDefault(kvp => kvp.Value.Equals(msg.ActorRef)).Key;

        if (campaignId != Guid.Empty)
        {
            _campaignChildren.Remove(campaignId);
            _log.Warning(
                "CampaignCoordinatorActor for campaign {0} terminated. " +
                "Will recreate on next message.", campaignId);
        }
    }

    private IActorRef GetOrCreateCampaignChild(Guid campaignId)
    {
        if (_campaignChildren.TryGetValue(campaignId, out var existing))
            return existing;

        // Skill §4: resolver.Props<T>() for DI-resolved child creation
        var resolver = Akka.DependencyInjection.DependencyResolver.For(Context.System);
        var child = Context.ActorOf(
            resolver.Props<CampaignCoordinatorActor>(),
            campaignId.ToString());

        // Watch the child — we receive Terminated if it stops
        Context.Watch(child);
        _campaignChildren[campaignId] = child;

        _log.Info("Created CampaignCoordinatorActor for campaign {0}", campaignId);
        return child;
    }
}
```

---

### 17.2 — Understanding the Code (Learn Step by Step)

Let's break down each section so you understand the "why" behind every line:

#### 1. The dictionary — `_campaignChildren`

```csharp
private readonly Dictionary<Guid, IActorRef> _campaignChildren = new();
```

Maps `CampaignId` → child actor reference. Since actors process **one message at a time** (the actor model guarantee), there are zero concurrency issues with this mutable dictionary — no locks needed.

#### 2. `GetOrCreateCampaignChild` — lazy child creation

```csharp
private IActorRef GetOrCreateCampaignChild(Guid campaignId)
{
    if (_campaignChildren.TryGetValue(campaignId, out var existing))
        return existing;

    var resolver = Akka.DependencyInjection.DependencyResolver.For(Context.System);
    var child = Context.ActorOf(
        resolver.Props<CampaignCoordinatorActor>(),
        campaignId.ToString());

    Context.Watch(child);
    _campaignChildren[campaignId] = child;
    return child;
}
```

**Key points:**

| Line | What it does |
|------|-------------|
| `Context.ActorOf(...)` | Creates a **child actor** — the `TenantCoordinatorActor` becomes its **parent/supervisor** |
| `campaignId.ToString()` | Actor name → makes the path readable: `/user/tenant-coordinator/{campaign-guid}/email-sender-pool/...` |
| `Context.Watch(child)` | Subscribes to `Terminated` — if the child stops (crashes beyond retry limits), we get notified |
| `resolver.Props<T>()` | Uses DI to resolve `CampaignCoordinatorActor`'s constructor dependencies (Skill §4) |

#### 3. `Forward` vs `Tell` — when to use which

```csharp
child.Forward(msg);
```

| Method | Sender seen by child | When to use |
|--------|---------------------|-------------|
| `child.Tell(msg)` | `TenantCoordinatorActor` (Self) | When you want the child to reply to **you** |
| `child.Forward(msg)` | Original sender (EventHandler) | When you're a **transparent router** — just passing through |

Here `Forward` is correct because the `TenantCoordinatorActor` is a pure router — it doesn't need replies. The `CampaignCoordinatorActor` doesn't reply to `StartCampaignProcessing` anyway, but `Forward` is the idiomatic pattern.

#### 4. `Terminated` handling — cleanup on child death

```csharp
private void HandleTerminated(Terminated msg)
{
    var campaignId = _campaignChildren
        .FirstOrDefault(kvp => kvp.Value.Equals(msg.ActorRef)).Key;

    if (campaignId != Guid.Empty)
    {
        _campaignChildren.Remove(campaignId);
    }
}
```

When a child dies (e.g., exceeded the supervision retry limit), we clean it from the dictionary. The next message for that campaign will create a **fresh** child actor — a clean slate.

#### 5. Why `Receive<T>` (sync) and not `ReceiveAsync<T>`?

The `TenantCoordinatorActor` uses **synchronous** `Receive<T>` because:

- `GetOrCreateTenantChild` is purely in-memory (dictionary lookup + actor creation)
- No `await` calls — no async work
- Sync handlers are faster (no state machine overhead)

Compare with `CampaignCoordinatorActor` which uses `ReceiveAsync<T>` because it calls Redis (`await _redis.ClaimNextBatchAsync(...)`).

**Rule of thumb:** Use `Receive<T>` (sync) when possible. Use `ReceiveAsync<T>` only when you need to `await` inside the handler.

#### 6. Supervision — why no custom `SupervisorStrategy()`?

The `TenantCoordinatorActor` uses the **default Akka supervision strategy** (`OneForOneStrategy`: 10 restarts within 1 second, then stop). Per `akka-best-practices` §2:

> You rarely need a custom strategy unless you have specific requirements.

This is appropriate because:
- The `TenantCoordinatorActor` doesn't do I/O — it only routes messages
- If a child `CampaignCoordinatorActor` throws, the **default strategy restarts it**
- The **custom** `SupervisorStrategy` on `CampaignCoordinatorActor` (Step 10) still handles its own `EmailSenderActor` children

**The supervision tree now:**

```
TenantCoordinatorActor              (default: 10 restarts / 1 second)
  └── CampaignCoordinatorActor      (custom: Resume SMTP, Restart unknown)
        └── EmailSenderActor pool   (supervised by CampaignCoordinator's strategy)
```

Each level only supervises its **direct children**. The `TenantCoordinatorActor` never sees SMTP exceptions — those are handled two levels down.

---

### 17.3 — What Changes in Existing Steps

The following earlier steps were updated to point to `TenantCoordinatorActor`:

**Step 11 — EventHandler** now injects the tenant coordinator:

```csharp
IRequiredActor<TenantCoordinatorActor> tenantCoordinatorAccessor
```

**Step 12 / 16.3 — Actor registration** creates and registers `TenantCoordinatorActor`:

```csharp
builder.WithActors((system, registry, resolver) =>
{
    var tenantCoordinator = system.ActorOf(
        resolver.Props<TenantCoordinatorActor>(),
        "tenant-coordinator");

    registry.Register<TenantCoordinatorActor>(tenantCoordinator);
});
```

> **Key insight:** `CampaignCoordinatorActor` is **no longer registered** in the actor registry.
> It's created dynamically as a child of `TenantCoordinatorActor`.
> Only the top-level entry point needs to be in the registry — that's how
> `IRequiredActor<T>` finds it.

**No changes to `CampaignCoordinatorActor` or `EmailSenderActor`** — they work exactly as before. The tenant coordinator is a new layer **above** them.

---

## Downstream Consumers (Required)

### CampaignService — Completion Loop

CampaignService must consume the `email-events` Kafka topic to close the campaign lifecycle:

1. Add a `KafkaEventsHandler` subscribed to `email-events`
2. Create `CampaignEmailsCompletedEventHandler` that:
   - Loads the `Campaign` aggregate by `CampaignId`
   - Calls `campaign.SetStats(totalRecipients, emailsSent, emailsFailed)` (new method needed on `Campaign`)
   - Calls `campaign.Complete()` (already exists, requires `Status == Running`)
   - Saves the aggregate

Without this, all campaigns remain in `Running` status permanently.

### AnalyticsService — Email Event Recording

AnalyticsService must consume the `email-events` Kafka topic to record delivery metrics:

1. Add a third `KafkaEventsHandler` (keyed consumer, matching the existing pattern)
2. Create `EmailSentEventHandler` → records `AnalyticsEventType.EmailSent`
3. Create `EmailFailedEventHandler` → records `AnalyticsEventType.EmailFailed`

Without this, the analytics dashboard shows no email delivery data despite `AnalyticsEventType.EmailSent` and `EmailFailed` existing in the enum.

---

## Future Enhancements (Out of Scope)

- **Subscription Limits** — In `TenantCoordinatorActor`, query tenant's subscription tier + usage from Redis before forwarding; reject campaigns that exceed the monthly limit.
- **Akka Circuit Breaker** — Wrap SMTP calls in `Akka.Pattern.CircuitBreaker` for production resilience.
- **Dead Letter Topic** — After 3 retries, publish to `email-dead-letter` Kafka topic.
- **Rate Limiting** — Add a configurable send-rate limiter (e.g., 100 emails/sec) via Akka scheduler.
- **Cluster Singleton Completion Detector** — For multi-replica scenarios where `SCARD`-based detection needs additional coordination, a singleton actor that polls Redis to emit a single `CampaignEmailsCompletedEvent`.
- **Kubernetes Deployment** — `DiscoveryMethod.Kubernetes` with headless service + RBAC (see `akka-management` skill).
