using FluentAssertions;
using InboxHero.AnalyticsService.Domain;
using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
using InboxHero.AnalyticsService.Infrastructure.AI;
using InboxHero.Shared.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace InboxHero.AnalyticsService.Tests.Infrastructure.AI;

public sealed class CampaignExecutiveSummaryGeneratorTests
{
    private static CampaignMetricsInput CreateSampleInput() =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Q4 Product Launch",
            "Meet the new InboxHero",
            "InboxHero Team",
            "VIP Customers",
            DateTimeOffset.UtcNow.AddHours(-2),
            new ExecutiveSummaryMetricsItem(
                100, 96, 4, 96d, 4d, 60, 48, 50d, 30, 24, 25d, 50d,
                [
                    new LinkHeatmapDistributionItem(Guid.NewGuid(), "https://inboxhero.io/demo", 20, 16, 66.67d, 16.67d),
                    new LinkHeatmapDistributionItem(Guid.NewGuid(), "https://inboxhero.io/docs", 10, 8, 33.33d, 8.33d)
                ]));

    [Fact]
    public async Task GenerateAsync_ReturnsUnavailable_WithoutCallingChatClient_WhenApiKeyIsEmpty()
    {
        var chatClient = Substitute.For<IChatClient>();
        var options = Options.Create(new GeminiOptions { ApiKey = string.Empty });
        var generator = new CampaignExecutiveSummaryGenerator(chatClient, options, NullLogger<CampaignExecutiveSummaryGenerator>.Instance);

        var outcome = await generator.GenerateAsync(CreateSampleInput(), CancellationToken.None);

        outcome.Status.Should().Be(ExecutiveSummaryStatus.Unavailable);
        outcome.FailureReason.Should().Contain("API key");
        await chatClient.DidNotReceiveWithAnyArgs().GetResponseAsync(default(IEnumerable<ChatMessage>)!, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GenerateAsync_ParsesMarkdownFencedJsonIntoAllFourSections()
    {
        var chatClient = Substitute.For<IChatClient>();
        var fencedJson = """
            ```json
            {
              "verdict": "Strong",
              "headline": "Strong 50% open rate and 25% CTR led by the demo CTA.",
              "overview": "Q4 Product Launch delivered to 96% of 100 recipients with 50% unique opens and 25% CTR.",
              "highlights": [
                { "title": "High Open Rate", "detail": "48 unique opens out of 96 delivered emails (50%).", "sentiment": "Positive" },
                { "title": "Moderate Bounce Rate", "detail": "4% of recipients bounced.", "sentiment": "Warning" }
              ],
              "linkTakeaways": [
                "https://inboxhero.io/demo captured 66.67% of all clicks.",
                "Secondary docs link drove 33.33% click share."
              ],
              "recommendations": [
                { "title": "Clean bounced addresses", "action": "Suppress hard bounces from VIP segment.", "expectedImpact": "Increase delivery rate above 98%.", "priority": "High" }
              ]
            }
            ```
            """;

        chatClient.GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(new ChatResponse(new ChatMessage(ChatRole.Assistant, fencedJson)) { ModelId = "gemini-2.5-flash" });

        var options = Options.Create(new GeminiOptions { ApiKey = "test-key", Model = "gemini-2.5-flash" });
        var generator = new CampaignExecutiveSummaryGenerator(chatClient, options, NullLogger<CampaignExecutiveSummaryGenerator>.Instance);

        var outcome = await generator.GenerateAsync(CreateSampleInput(), CancellationToken.None);

        outcome.Status.Should().Be(ExecutiveSummaryStatus.Completed);
        outcome.Verdict.Should().Be(ExecutiveVerdict.Strong);
        outcome.Headline.Should().Contain("50% open rate");
        outcome.Overview.Should().Contain("96%");
        outcome.ModelId.Should().Be("gemini-2.5-flash");
        outcome.Highlights.Should().HaveCount(2);
        outcome.Highlights[0].Sentiment.Should().Be(InsightSentiment.Positive);
        outcome.Highlights[1].Sentiment.Should().Be(InsightSentiment.Warning);
        outcome.LinkTakeaways.Should().HaveCount(2);
        outcome.Recommendations.Should().ContainSingle();
        outcome.Recommendations[0].Priority.Should().Be(RecommendationPriority.High);
    }

    [Fact]
    public async Task GenerateAsync_ReturnsFailed_WhenChatClientThrows()
    {
        var chatClient = Substitute.For<IChatClient>();
        chatClient.GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Upstream 503"));

        var options = Options.Create(new GeminiOptions { ApiKey = "test-key" });
        var generator = new CampaignExecutiveSummaryGenerator(chatClient, options, NullLogger<CampaignExecutiveSummaryGenerator>.Instance);

        var outcome = await generator.GenerateAsync(CreateSampleInput(), CancellationToken.None);

        outcome.Status.Should().Be(ExecutiveSummaryStatus.Failed);
        outcome.FailureReason.Should().Contain("AI summary generation failed").And.NotContain("503");
    }

    [Fact]
    public async Task GenerateAsync_ReturnsFailed_WhenResponseIsMalformedJson()
    {
        var chatClient = Substitute.For<IChatClient>();
        chatClient.GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(new ChatResponse(new ChatMessage(ChatRole.Assistant, "{ not valid json")));

        var options = Options.Create(new GeminiOptions { ApiKey = "test-key" });
        var generator = new CampaignExecutiveSummaryGenerator(chatClient, options, NullLogger<CampaignExecutiveSummaryGenerator>.Instance);

        var outcome = await generator.GenerateAsync(CreateSampleInput(), CancellationToken.None);

        outcome.Status.Should().Be(ExecutiveSummaryStatus.Failed);
        outcome.FailureReason.Should().Contain("malformed JSON");
    }
}
