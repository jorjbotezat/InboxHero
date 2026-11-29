using FluentAssertions;
using InboxHero.AnalyticsService.Domain;
using InboxHero.AnalyticsService.Features.Summaries.GenerateExecutiveSummary;
using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
using InboxHero.AnalyticsService.Infrastructure;
using InboxHero.AnalyticsService.Infrastructure.AI;
using InboxHero.AnalyticsService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace InboxHero.AnalyticsService.Tests.Features;

public sealed class ExecutiveSummaryHandlersTests
{
    private static AnalyticsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AnalyticsDbContext(options);
    }

    private static CampaignMetricsInput CreateMetricsInput(Guid tenantId, Guid campaignId) =>
        new(
            campaignId,
            tenantId,
            "Welcome Series",
            "Welcome aboard!",
            "InboxHero",
            "New Users",
            DateTimeOffset.UtcNow,
            new ExecutiveSummaryMetricsItem(50, 48, 2, 96d, 4d, 30, 24, 50d, 12, 10, 20.83d, 41.67d, []));

    private static ExecutiveSummaryGenerationOutcome CreateCompletedOutcome(string headline = "Strong engagement.") =>
        ExecutiveSummaryGenerationOutcome.Completed(
            ExecutiveVerdict.Strong,
            headline,
            "Campaign delivered to 96% of recipients with 50% open rate.",
            [new EngagementHighlightItem("High Open Rate", "50% unique opens.", InsightSentiment.Positive)],
            ["Top CTA drove 80% of clicks."],
            [new ActionableRecommendationItem("Follow up", "Send reminder to non-openers.", "+10% opens", RecommendationPriority.High)],
            "gemini-2.5-flash");

    [Fact]
    public async Task GetExecutiveSummary_ReturnsPersistedSummary_WhenExists()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var entity = CampaignExecutiveSummary.Create(tenantId, campaignId);
        var metrics = CreateMetricsInput(tenantId, campaignId).Metrics;

        entity.MarkCompleted(
            ExecutiveVerdict.Healthy,
            "Healthy results",
            "Overview text",
            ExecutiveSummaryMapper.SerializeHighlights([new EngagementHighlightItem("Title", "Detail", InsightSentiment.Positive)]),
            ExecutiveSummaryMapper.SerializeLinkTakeaways(["Takeaway 1"]),
            ExecutiveSummaryMapper.SerializeRecommendations([new ActionableRecommendationItem("Rec", "Act", "Impact", RecommendationPriority.Medium)]),
            ExecutiveSummaryMapper.SerializeMetrics(metrics),
            "gemini-2.5-flash",
            DateTimeOffset.UtcNow);

        db.CampaignExecutiveSummaries.Add(entity);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var reader = Substitute.For<ICampaignMetricsSnapshotReader>();
        var handler = new GetExecutiveSummaryQueryHandler(db, reader);

        var result = await handler.Handle(new GetExecutiveSummaryQuery(campaignId, tenantId), CancellationToken.None);

        result.Should().NotBeNull();
        result.Status.Should().Be(ExecutiveSummaryStatus.Completed);
        result.Verdict.Should().Be(ExecutiveVerdict.Healthy);
        result.Headline.Should().Be("Healthy results");
        result.Highlights.Should().ContainSingle();
        result.LinkTakeaways.Should().ContainSingle();
        result.Recommendations.Should().ContainSingle();
        result.Metrics.EmailsSent.Should().Be(48);
        await reader.DidNotReceiveWithAnyArgs().ReadAsync(Guid.Empty, Guid.Empty, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetExecutiveSummary_ReturnsNotGeneratedWithLiveMetrics_WhenCampaignExistsWithoutSummary()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var reader = Substitute.For<ICampaignMetricsSnapshotReader>();
        reader.ReadAsync(tenantId, campaignId, Arg.Any<CancellationToken>())
            .Returns(CreateMetricsInput(tenantId, campaignId));

        var handler = new GetExecutiveSummaryQueryHandler(db, reader);
        var result = await handler.Handle(new GetExecutiveSummaryQuery(campaignId, tenantId), CancellationToken.None);

        result.Should().NotBeNull();
        result.Status.Should().Be(ExecutiveSummaryStatus.NotGenerated);
        result.Metrics.EmailsSent.Should().Be(48);
    }

    [Fact]
    public async Task GetExecutiveSummary_ReturnsNull_WhenCampaignMissingOrWrongTenant()
    {
        await using var db = CreateDbContext();
        var reader = Substitute.For<ICampaignMetricsSnapshotReader>();
        reader.ReadAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((CampaignMetricsInput?)null);

        var handler = new GetExecutiveSummaryQueryHandler(db, reader);
        var result = await handler.Handle(new GetExecutiveSummaryQuery(Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task GenerateExecutiveSummary_PersistsSummary_RefreshesMv_AndNotifiesBroadcaster()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        var mvRefresher = Substitute.For<IMaterializedViewRefresher>();
        var reader = Substitute.For<ICampaignMetricsSnapshotReader>();
        var generator = Substitute.For<ICampaignExecutiveSummaryGenerator>();
        var broadcaster = Substitute.For<ICampaignMetricsBroadcaster>();

        reader.ReadAsync(tenantId, campaignId, Arg.Any<CancellationToken>())
            .Returns(CreateMetricsInput(tenantId, campaignId));
        generator.GenerateAsync(Arg.Any<CampaignMetricsInput>(), Arg.Any<CancellationToken>())
            .Returns(CreateCompletedOutcome());

        var handler = new GenerateExecutiveSummaryCommandHandler(
            db, mvRefresher, reader, generator, broadcaster, NullLogger<GenerateExecutiveSummaryCommandHandler>.Instance);

        var result = await handler.Handle(
            new GenerateExecutiveSummaryCommand(campaignId, tenantId, ForceRegenerate: true),
            CancellationToken.None);

        result.Should().NotBeNull();
        result.Status.Should().Be(ExecutiveSummaryStatus.Completed);
        result.Verdict.Should().Be(ExecutiveVerdict.Strong);

        var persisted = await db.CampaignExecutiveSummaries.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        persisted.CampaignId.Should().Be(campaignId);
        persisted.TenantId.Should().Be(tenantId);
        persisted.Status.Should().Be(ExecutiveSummaryStatus.Completed);

        await mvRefresher.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
        broadcaster.Received(1).NotifyExecutiveSummaryUpdated(tenantId, campaignId, true);
    }

    [Fact]
    public async Task GenerateExecutiveSummary_SkipsRegeneration_WhenForceRegenerateIsFalseAndCompletedExists()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        var existing = CampaignExecutiveSummary.Create(tenantId, campaignId);
        existing.MarkCompleted(
            ExecutiveVerdict.Strong,
            "Original headline",
            "Original overview",
            "[]", "[]", "[]",
            ExecutiveSummaryMapper.SerializeMetrics(CreateMetricsInput(tenantId, campaignId).Metrics),
            "gemini-2.5-flash",
            DateTimeOffset.UtcNow);
        db.CampaignExecutiveSummaries.Add(existing);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var mvRefresher = Substitute.For<IMaterializedViewRefresher>();
        var reader = Substitute.For<ICampaignMetricsSnapshotReader>();
        var generator = Substitute.For<ICampaignExecutiveSummaryGenerator>();
        var broadcaster = Substitute.For<ICampaignMetricsBroadcaster>();

        var handler = new GenerateExecutiveSummaryCommandHandler(
            db, mvRefresher, reader, generator, broadcaster, NullLogger<GenerateExecutiveSummaryCommandHandler>.Instance);

        var result = await handler.Handle(
            new GenerateExecutiveSummaryCommand(campaignId, tenantId, ForceRegenerate: false),
            CancellationToken.None);

        result.Should().NotBeNull();
        result.Headline.Should().Be("Original headline");
        await generator.DidNotReceiveWithAnyArgs().GenerateAsync(default!, TestContext.Current.CancellationToken);
        broadcaster.DidNotReceiveWithAnyArgs().NotifyExecutiveSummaryUpdated(Guid.Empty, Guid.Empty, default);
    }

    [Fact]
    public async Task GenerateExecutiveSummary_PreservesPriorCompletedSummary_WhenForcedRegenerationFails()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        var existing = CampaignExecutiveSummary.Create(tenantId, campaignId);
        existing.MarkCompleted(
            ExecutiveVerdict.Strong,
            "Preserved headline",
            "Preserved overview",
            "[]", "[]", "[]",
            ExecutiveSummaryMapper.SerializeMetrics(CreateMetricsInput(tenantId, campaignId).Metrics),
            "gemini-2.5-flash",
            DateTimeOffset.UtcNow);
        db.CampaignExecutiveSummaries.Add(existing);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var mvRefresher = Substitute.For<IMaterializedViewRefresher>();
        var reader = Substitute.For<ICampaignMetricsSnapshotReader>();
        var generator = Substitute.For<ICampaignExecutiveSummaryGenerator>();
        var broadcaster = Substitute.For<ICampaignMetricsBroadcaster>();

        reader.ReadAsync(tenantId, campaignId, Arg.Any<CancellationToken>())
            .Returns(CreateMetricsInput(tenantId, campaignId));
        generator.GenerateAsync(Arg.Any<CampaignMetricsInput>(), Arg.Any<CancellationToken>())
            .Returns(ExecutiveSummaryGenerationOutcome.Failed("Gemini quota exceeded"));

        var handler = new GenerateExecutiveSummaryCommandHandler(
            db, mvRefresher, reader, generator, broadcaster, NullLogger<GenerateExecutiveSummaryCommandHandler>.Instance);

        var result = await handler.Handle(
            new GenerateExecutiveSummaryCommand(campaignId, tenantId, ForceRegenerate: true),
            CancellationToken.None);

        result.Should().NotBeNull();
        result.Status.Should().Be(ExecutiveSummaryStatus.Failed);
        result.FailureReason.Should().Contain("quota exceeded");

        var persisted = await db.CampaignExecutiveSummaries.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        persisted.Status.Should().Be(ExecutiveSummaryStatus.Completed);
        persisted.Headline.Should().Be("Preserved headline");
    }
}
