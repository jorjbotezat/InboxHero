using FluentAssertions;

using InboxHero.AnalyticsService.Domain;

using Xunit;

namespace InboxHero.AnalyticsService.Tests.Domain;

public sealed class CampaignExecutiveSummaryTests
{
    [Fact]
    public void Create_InitializesGeneratingStatusAndIds()
    {
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        var summary = CampaignExecutiveSummary.Create(tenantId, campaignId);

        summary.Id.Should().NotBeEmpty();
        summary.TenantId.Should().Be(tenantId);
        summary.CampaignId.Should().Be(campaignId);
        summary.Status.Should().Be(ExecutiveSummaryStatus.Generating);
        summary.Verdict.Should().BeNull();
    }

    [Fact]
    public void MarkCompleted_SetsFieldsAndTruncatesHeadlineAndModelId()
    {
        var summary = CampaignExecutiveSummary.Create(Guid.NewGuid(), Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var longHeadline = new string('H', 450);
        var longModel = new string('M', 150);

        summary.MarkCompleted(
            ExecutiveVerdict.Strong,
            longHeadline,
            "Overview text",
            "[{\"title\":\"High opens\"}]",
            "[]",
            "[]",
            "{\"sent\":100}",
            longModel,
            now);

        summary.Status.Should().Be(ExecutiveSummaryStatus.Completed);
        summary.Verdict.Should().Be(ExecutiveVerdict.Strong);
        summary.Headline.Should().HaveLength(400);
        summary.ModelId.Should().HaveLength(100);
        summary.Overview.Should().Be("Overview text");
        summary.FailureReason.Should().BeNull();
        summary.GeneratedAt.Should().Be(now);
        summary.UpdatedAt.Should().Be(now);
    }

    [Fact]
    public void MarkUnavailable_AndMarkFailed_ResetContentAndTruncateReason()
    {
        var summary = CampaignExecutiveSummary.Create(Guid.NewGuid(), Guid.NewGuid());
        var t1 = DateTimeOffset.UtcNow;
        var longReason = new string('R', 600);

        summary.MarkUnavailable(longReason, "{\"sent\":0}", t1);
        summary.Status.Should().Be(ExecutiveSummaryStatus.Unavailable);
        summary.Verdict.Should().BeNull();
        summary.FailureReason.Should().HaveLength(500);
        summary.Headline.Should().BeEmpty();

        var t2 = t1.AddMinutes(1);
        summary.MarkFailed("Provider timeout", "{\"sent\":10}", t2);
        summary.Status.Should().Be(ExecutiveSummaryStatus.Failed);
        summary.FailureReason.Should().Be("Provider timeout");
        summary.UpdatedAt.Should().Be(t2);
    }
}
