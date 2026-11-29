using FluentAssertions;
using InboxHero.AnalyticsService.Domain;
using InboxHero.AnalyticsService.Infrastructure.AI;
using InboxHero.AnalyticsService.Infrastructure.DbContexts;
using InboxHero.Shared.Contracts.Analytics;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InboxHero.AnalyticsService.Tests.Infrastructure.AI;

public sealed class CampaignMetricsSnapshotReaderTests
{
    private static AnalyticsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AnalyticsDbContext(options);
    }

    [Fact]
    public async Task ReadAsync_ComputesAllDerivedRatesAndLinkDistribution()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        db.CampaignSnapshots.Add(new CampaignSnapshot
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CampaignId = campaignId,
            CampaignName = "Spring Promo",
            FromName = "InboxHero",
            FromEmail = "promo@inboxhero.io",
            Subject = "25% Off Today",
            SegmentId = Guid.NewGuid(),
            SegmentName = "Active Subscribers",
            SegmentCriteriaJson = "{}",
            TemplateId = Guid.NewGuid(),
            HtmlTemplate = "<html><body>Promo</body></html>",
            RecipientCount = 10,
            CreatedAt = now
        });

        var link1 = new CampaignLink(Guid.NewGuid(), tenantId, campaignId, "https://inboxhero.io/pricing", 0);
        var link2 = new CampaignLink(Guid.NewGuid(), tenantId, campaignId, "https://inboxhero.io/blog", 1);
        var otherTenantLink = new CampaignLink(Guid.NewGuid(), otherTenantId, campaignId, "https://other.io", 0);
        db.CampaignLinks.AddRange(link1, link2, otherTenantLink);

        var contacts = Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToList();

        // 8 sent, 2 failed
        for (var i = 0; i < 8; i++)
        {
            db.AnalyticsEvents.Add(CreateEvent($"sent-{i}", AnalyticsEventType.EmailSent, tenantId, campaignId, contacts[i], now));
        }

        for (var i = 8; i < 10; i++)
        {
            db.AnalyticsEvents.Add(CreateEvent($"fail-{i}", AnalyticsEventType.EmailFailed, tenantId, campaignId, contacts[i], now));
        }

        // 4 unique opens (5 total opens)
        db.AnalyticsEvents.AddRange(
            CreateEvent("open-0a", AnalyticsEventType.EmailOpened, tenantId, campaignId, contacts[0], now),
            CreateEvent("open-0b", AnalyticsEventType.EmailOpened, tenantId, campaignId, contacts[0], now.AddMinutes(1)),
            CreateEvent("open-1", AnalyticsEventType.EmailOpened, tenantId, campaignId, contacts[1], now),
            CreateEvent("open-2", AnalyticsEventType.EmailOpened, tenantId, campaignId, contacts[2], now),
            CreateEvent("open-3", AnalyticsEventType.EmailOpened, tenantId, campaignId, contacts[3], now));

        // 2 unique clicks (4 total clicks: 3 on link1, 1 on link2)
        db.AnalyticsEvents.AddRange(
            CreateEvent("click-0a", AnalyticsEventType.LinkClicked, tenantId, campaignId, contacts[0], now, link1.Id, link1.OriginalUrl),
            CreateEvent("click-0b", AnalyticsEventType.LinkClicked, tenantId, campaignId, contacts[0], now.AddMinutes(1), link1.Id, link1.OriginalUrl),
            CreateEvent("click-1a", AnalyticsEventType.LinkClicked, tenantId, campaignId, contacts[1], now, link1.Id, link1.OriginalUrl),
            CreateEvent("click-1b", AnalyticsEventType.LinkClicked, tenantId, campaignId, contacts[1], now.AddMinutes(2), link2.Id, link2.OriginalUrl),
            // Other tenant event should be ignored
            CreateEvent("other-sent", AnalyticsEventType.EmailSent, otherTenantId, campaignId, Guid.NewGuid(), now));

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var reader = new CampaignMetricsSnapshotReader(db);
        var result = await reader.ReadAsync(tenantId, campaignId, CancellationToken.None);

        result.Should().NotBeNull();
        result.CampaignName.Should().Be("Spring Promo");
        result.Subject.Should().Be("25% Off Today");
        result.SegmentName.Should().Be("Active Subscribers");

        var m = result.Metrics;
        m.TotalRecipients.Should().Be(10);
        m.EmailsSent.Should().Be(8);
        m.EmailsFailed.Should().Be(2);
        m.DeliveryRatePercent.Should().Be(80d);
        m.BounceFailureRatePercent.Should().Be(20d);
        m.TotalOpens.Should().Be(5);
        m.UniqueOpens.Should().Be(4);
        m.OpenRatePercent.Should().Be(50d);
        m.TotalClicks.Should().Be(4);
        m.UniqueClicks.Should().Be(2);
        m.ClickThroughRatePercent.Should().Be(25d);
        m.ClickToOpenRatePercent.Should().Be(50d);

        m.LinkDistribution.Should().HaveCount(2);
        m.LinkDistribution[0].OriginalUrl.Should().Be("https://inboxhero.io/pricing");
        m.LinkDistribution[0].TotalClicks.Should().Be(3);
        m.LinkDistribution[0].UniqueClicks.Should().Be(2);
        m.LinkDistribution[0].ClickSharePercent.Should().Be(75d);
        m.LinkDistribution[0].LinkCtrPercent.Should().Be(25d);

        m.LinkDistribution[1].OriginalUrl.Should().Be("https://inboxhero.io/blog");
        m.LinkDistribution[1].TotalClicks.Should().Be(1);
        m.LinkDistribution[1].ClickSharePercent.Should().Be(25d);
    }

    [Fact]
    public async Task ReadAsync_ReturnsNull_WhenCampaignDoesNotExistForTenant()
    {
        await using var db = CreateDbContext();
        var reader = new CampaignMetricsSnapshotReader(db);

        var result = await reader.ReadAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task ReadAsync_WorksWithoutCampaignSnapshot_WhenAnalyticsEventsExist()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        db.AnalyticsEvents.Add(CreateEvent("e-1", AnalyticsEventType.EmailSent, tenantId, campaignId, contactId, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var reader = new CampaignMetricsSnapshotReader(db);
        var result = await reader.ReadAsync(tenantId, campaignId, CancellationToken.None);

        result.Should().NotBeNull();
        result.CampaignName.Should().BeNull();
        result.Metrics.TotalRecipients.Should().Be(1);
        result.Metrics.EmailsSent.Should().Be(1);
        result.Metrics.DeliveryRatePercent.Should().Be(100d);
    }

    private static AnalyticsEvent CreateEvent(
        string id,
        AnalyticsEventType type,
        Guid tenantId,
        Guid campaignId,
        Guid contactId,
        DateTimeOffset timestamp,
        Guid? linkId = null,
        string? url = null) =>
        new()
        {
            Id = id,
            EventType = type,
            TenantId = tenantId,
            CampaignId = campaignId,
            ContactId = contactId,
            Timestamp = timestamp,
            LinkId = linkId,
            Url = url
        };
}
