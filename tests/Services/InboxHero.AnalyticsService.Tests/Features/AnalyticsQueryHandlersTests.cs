using System.Text.Json;
using FluentAssertions;
using InboxHero.AnalyticsService.Domain;
using InboxHero.AnalyticsService.Features.Contacts.GetContactCampaigns;
using InboxHero.AnalyticsService.Features.Recipients.GetCampaignRecipients;
using InboxHero.AnalyticsService.Features.Snapshots.GetCampaignSnapshot;
using InboxHero.AnalyticsService.Features.Summaries.GetCampaignSummary;
using InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;
using InboxHero.AnalyticsService.Infrastructure.DbContexts;
using InboxHero.Shared.Contracts.Analytics;
using InboxHero.Shared.Contracts.Contacts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace InboxHero.AnalyticsService.Tests.Features;

public sealed class AnalyticsQueryHandlersTests
{
    private static AnalyticsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AnalyticsDbContext(options);
    }

    [Fact]
    public async Task GetCampaignSnapshot_ShouldReturnSnapshot_OnlyForMatchingTenant()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 3, 15, 9, 0, 0, TimeSpan.Zero);

        db.CampaignSnapshots.Add(new CampaignSnapshot
        {
            Id = Guid.NewGuid(),
            CampaignId = campaignId,
            TenantId = tenantId,
            CampaignName = "March Product Launch",
            FromName = "InboxHero Team",
            FromEmail = "news@inboxhero.io",
            Subject = "Introducing v2.0",
            SegmentId = segmentId,
            SegmentName = "Active Subscribers",
            SegmentCriteriaJson = "{}",
            TemplateId = templateId,
            HtmlTemplate = "<html><body><h1>Hello!</h1></body></html>",
            RecipientCount = 42,
            CreatedAt = createdAt
        });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetCampaignSnapshotQueryHandler(db);

        var found = await handler.Handle(new GetCampaignSnapshotQuery(campaignId, tenantId), CancellationToken.None);
        var wrongTenant = await handler.Handle(new GetCampaignSnapshotQuery(campaignId, otherTenantId), CancellationToken.None);

        found.Should().NotBeNull();
        found.CampaignId.Should().Be(campaignId);
        found.CampaignName.Should().Be("March Product Launch");
        found.Subject.Should().Be("Introducing v2.0");
        found.HtmlTemplate.Should().Contain("<h1>Hello!</h1>");
        found.RecipientCount.Should().Be(42);
        wrongTenant.Should().BeNull();
    }

    [Fact]
    public async Task GetCampaignSummary_ShouldAggregateLiveEvents_InNonRelationalFallback()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contact1 = Guid.NewGuid();
        var contact2 = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        db.AnalyticsEvents.AddRange(
            new AnalyticsEvent
            {
                Id = "evt-1",
                EventType = AnalyticsEventType.EmailSent,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now
            },
            new AnalyticsEvent
            {
                Id = "evt-2",
                EventType = AnalyticsEventType.EmailSent,
                CampaignId = campaignId,
                ContactId = contact2,
                TenantId = tenantId,
                Timestamp = now
            },
            new AnalyticsEvent
            {
                Id = "evt-3",
                EventType = AnalyticsEventType.EmailOpened,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now.AddMinutes(5)
            },
            new AnalyticsEvent
            {
                Id = "evt-4",
                EventType = AnalyticsEventType.EmailOpened,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now.AddMinutes(10)
            },
            new AnalyticsEvent
            {
                Id = "evt-5",
                EventType = AnalyticsEventType.LinkClicked,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now.AddMinutes(12),
                LinkId = Guid.NewGuid(),
                Url = "https://inboxhero.io/docs"
            });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetCampaignSummaryQueryHandler(db, NullLogger<GetCampaignSummaryQueryHandler>.Instance);

        var summary = await handler.Handle(new GetCampaignSummaryQuery(campaignId, tenantId), CancellationToken.None);

        summary.Should().NotBeNull();
        summary.EmailsSent.Should().Be(2);
        summary.EmailsOpened.Should().Be(2);
        summary.UniqueOpens.Should().Be(1);
        summary.TotalClicks.Should().Be(1);
        summary.UniqueClicks.Should().Be(1);
    }

    [Fact]
    public async Task GetCampaignRecipients_ShouldReturnEngagementDetails_AndApplyEventFilter()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contact1 = Guid.NewGuid();
        var contact2 = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 3, 15, 9, 0, 0, TimeSpan.Zero);

        var contact1Json = JsonSerializer.Serialize(new ContactSearchDocument
        {
            Id = contact1,
            TenantId = tenantId,
            Email = "alice@acme.com",
            FirstName = "Alice",
            LastName = "Mercer",
            Company = "Acme Corp"
        });
        var contact2Json = JsonSerializer.Serialize(new ContactSearchDocument
        {
            Id = contact2,
            TenantId = tenantId,
            Email = "bob@acme.com",
            FirstName = "Bob",
            LastName = "Stone",
            Company = "Acme Corp"
        });

        db.CampaignRecipients.AddRange(
            new CampaignRecipient
            {
                Id = Guid.NewGuid(),
                CampaignId = campaignId,
                TenantId = tenantId,
                ContactId = contact1,
                ContactContent = contact1Json,
                CreatedAt = now
            },
            new CampaignRecipient
            {
                Id = Guid.NewGuid(),
                CampaignId = campaignId,
                TenantId = tenantId,
                ContactId = contact2,
                ContactContent = contact2Json,
                CreatedAt = now.AddSeconds(1)
            });

        db.AnalyticsEvents.AddRange(
            new AnalyticsEvent
            {
                Id = "r-1",
                EventType = AnalyticsEventType.EmailSent,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now.AddMinutes(1)
            },
            new AnalyticsEvent
            {
                Id = "r-2",
                EventType = AnalyticsEventType.EmailOpened,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now.AddMinutes(10)
            },
            new AnalyticsEvent
            {
                Id = "r-3",
                EventType = AnalyticsEventType.EmailOpened,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now.AddMinutes(25)
            },
            new AnalyticsEvent
            {
                Id = "r-4",
                EventType = AnalyticsEventType.LinkClicked,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now.AddMinutes(12),
                LinkId = Guid.NewGuid(),
                Url = "https://inboxhero.io/cta"
            },
            new AnalyticsEvent
            {
                Id = "r-5",
                EventType = AnalyticsEventType.EmailFailed,
                CampaignId = campaignId,
                ContactId = contact2,
                TenantId = tenantId,
                Timestamp = now.AddMinutes(2)
            });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetCampaignRecipientsQueryHandler(db);

        var allResult = await handler.Handle(
            new GetCampaignRecipientsQuery(campaignId, tenantId, Page: 1, PageSize: 10, Filter: "all"),
            CancellationToken.None);

        allResult.TotalCount.Should().Be(2);
        var alice = allResult.Items.Single(i => i.ContactId == contact1);
        alice.Email.Should().Be("alice@acme.com");
        alice.FirstName.Should().Be("Alice");
        alice.DeliveryStatus.Should().Be("Sent");
        alice.OpenCount.Should().Be(2);
        alice.FirstOpenedAt.Should().Be(now.AddMinutes(10));
        alice.LastOpenedAt.Should().Be(now.AddMinutes(25));
        alice.ClickCount.Should().Be(1);
        alice.ClickedUrls.Should().ContainSingle("https://inboxhero.io/cta");

        var bob = allResult.Items.Single(i => i.ContactId == contact2);
        bob.DeliveryStatus.Should().Be("Failed");
        bob.OpenCount.Should().Be(0);

        var openedOnly = await handler.Handle(
            new GetCampaignRecipientsQuery(campaignId, tenantId, Page: 1, PageSize: 10, Filter: "opened"),
            CancellationToken.None);

        openedOnly.TotalCount.Should().Be(1);
        openedOnly.Items.Should().ContainSingle(i => i.ContactId == contact1);
    }

    [Fact]
    public async Task GetContactCampaigns_ShouldReturnOrderedCampaignHistory_WithOpensAndLinkClicks()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var campaign1 = Guid.NewGuid();
        var campaign2 = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var t1 = new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 3, 20, 14, 0, 0, TimeSpan.Zero);

        db.CampaignRecipients.AddRange(
            new CampaignRecipient
            {
                Id = Guid.NewGuid(),
                CampaignId = campaign1,
                TenantId = tenantId,
                ContactId = contactId,
                ContactContent = "{}",
                CreatedAt = t1
            },
            new CampaignRecipient
            {
                Id = Guid.NewGuid(),
                CampaignId = campaign2,
                TenantId = tenantId,
                ContactId = contactId,
                ContactContent = "{}",
                CreatedAt = t2
            });

        db.AnalyticsEvents.AddRange(
            new AnalyticsEvent
            {
                Id = "c-1",
                EventType = AnalyticsEventType.EmailSent,
                CampaignId = campaign1,
                ContactId = contactId,
                TenantId = tenantId,
                Timestamp = t1.AddMinutes(1)
            },
            new AnalyticsEvent
            {
                Id = "c-2",
                EventType = AnalyticsEventType.EmailSent,
                CampaignId = campaign2,
                ContactId = contactId,
                TenantId = tenantId,
                Timestamp = t2.AddMinutes(1)
            },
            new AnalyticsEvent
            {
                Id = "c-3",
                EventType = AnalyticsEventType.EmailOpened,
                CampaignId = campaign2,
                ContactId = contactId,
                TenantId = tenantId,
                Timestamp = t2.AddMinutes(15)
            },
            new AnalyticsEvent
            {
                Id = "c-4",
                EventType = AnalyticsEventType.EmailOpened,
                CampaignId = campaign2,
                ContactId = contactId,
                TenantId = tenantId,
                Timestamp = t2.AddMinutes(45)
            },
            new AnalyticsEvent
            {
                Id = "c-5",
                EventType = AnalyticsEventType.LinkClicked,
                CampaignId = campaign2,
                ContactId = contactId,
                TenantId = tenantId,
                Timestamp = t2.AddMinutes(16),
                LinkId = linkId,
                Url = "https://inboxhero.io/spring"
            },
            new AnalyticsEvent
            {
                Id = "c-6",
                EventType = AnalyticsEventType.LinkClicked,
                CampaignId = campaign2,
                ContactId = contactId,
                TenantId = tenantId,
                Timestamp = t2.AddMinutes(46),
                LinkId = linkId,
                Url = "https://inboxhero.io/spring"
            });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetContactCampaignsQueryHandler(db);

        var result = await handler.Handle(new GetContactCampaignsQuery(contactId, tenantId), CancellationToken.None);

        result.Should().HaveCount(2);
        // Most recent campaign first
        result[0].CampaignId.Should().Be(campaign2);
        result[0].HasOpened.Should().BeTrue();
        result[0].OpenCount.Should().Be(2);
        result[0].FirstOpenedAt.Should().Be(t2.AddMinutes(15));
        result[0].LastOpenedAt.Should().Be(t2.AddMinutes(45));
        result[0].OpenTimestamps.Should().Equal(t2.AddMinutes(15), t2.AddMinutes(45));
        result[0].HasClicked.Should().BeTrue();
        result[0].TotalClicks.Should().Be(2);
        result[0].ClickedLinks.Should().ContainSingle();
        result[0].ClickedLinks[0].Url.Should().Be("https://inboxhero.io/spring");
        result[0].ClickedLinks[0].ClickCount.Should().Be(2);
        result[0].ClickedLinks[0].ClickTimestamps.Should().Equal(t2.AddMinutes(16), t2.AddMinutes(46));

        result[1].CampaignId.Should().Be(campaign1);
        result[1].HasOpened.Should().BeFalse();
        result[1].HasClicked.Should().BeFalse();
    }

    [Fact]
    public async Task GetLinkSummaries_ShouldIncludeUnclickedLinks_WithZeroCounts()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var clickedLink = new CampaignLink(Guid.NewGuid(), tenantId, campaignId, "https://inboxhero.io/pricing", 0);
        var unclickedLink = new CampaignLink(Guid.NewGuid(), tenantId, campaignId, "https://inboxhero.io/terms", 1);

        db.CampaignLinks.AddRange(clickedLink, unclickedLink);
        db.AnalyticsEvents.Add(new AnalyticsEvent
        {
            Id = "lnk-1",
            EventType = AnalyticsEventType.LinkClicked,
            CampaignId = campaignId,
            ContactId = contactId,
            TenantId = tenantId,
            Timestamp = DateTimeOffset.UtcNow,
            LinkId = clickedLink.Id,
            Url = clickedLink.OriginalUrl
        });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetLinkSummariesQueryHandler(db);

        var links = await handler.Handle(new GetLinkSummariesQuery(campaignId, tenantId), CancellationToken.None);

        links.Should().HaveCount(2);
        links[0].LinkId.Should().Be(clickedLink.Id);
        links[0].TotalClicks.Should().Be(1);
        links[0].UniqueClicks.Should().Be(1);

        links[1].LinkId.Should().Be(unclickedLink.Id);
        links[1].TotalClicks.Should().Be(0);
        links[1].UniqueClicks.Should().Be(0);
    }
}
