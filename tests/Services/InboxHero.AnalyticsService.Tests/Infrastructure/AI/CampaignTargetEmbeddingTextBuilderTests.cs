namespace InboxHero.AnalyticsService.Tests.Infrastructure.AI;

public sealed class CampaignTargetEmbeddingTextBuilderTests
{
    [Fact]
    public void Build_CombinesNameSubjectAndCleanedUrls_StrippingQueryAndFragment()
    {
        var result = CampaignTargetEmbeddingTextBuilder.Build(
            "  Spring Launch 2026  ",
            "  Save 25% on Pro Plans ",
            [
                "https://acme.com/pricing/enterprise-plan?utm_source=email&id=123#faq",
                "https://docs.acme.com/getting_started/v2/"
            ]);

        result.Should().Be(
            "Spring Launch 2026 Save 25% on Pro Plans acme.com pricing enterprise plan docs.acme.com getting started v2");
    }

    [Fact]
    public void Build_DeduplicatesCleanedUrls_AndSkipsInvalidOrEmptyUrls()
    {
        var result = CampaignTargetEmbeddingTextBuilder.Build(
            "Promo",
            "Offer",
            [
                "https://acme.com/pricing?a=1",
                "HTTPS://ACME.COM/pricing?b=2#top",
                "https://acme.com/",
                "not-a-valid-url",
                "mailto:sales@acme.com",
                "   ",
                null!
            ]);

        result.Should().Be("Promo Offer acme.com pricing acme.com");
    }

    [Fact]
    public void Build_WithNullAndWhitespaceInputs_ReturnsEmptyOrAvailableParts()
    {
        CampaignTargetEmbeddingTextBuilder.Build(null, "   ", null).Should().BeEmpty();
        CampaignTargetEmbeddingTextBuilder.Build("Only Name", null).Should().Be("Only Name");
    }

    [Fact]
    public async Task GenerateSafeVectorAsync_UsesEmbeddingGenerator_WhenValidVectorReturned()
    {
        var expected = Enumerable.Range(0, DeterministicEmbeddingHelper.DefaultDimensions)
            .Select(i => (i + 1) * 0.001f)
            .ToArray();

        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(new GeneratedEmbeddings<Embedding<float>>([new Embedding<float>(expected)]));

        var vector = await CampaignTargetEmbeddingTextBuilder.GenerateSafeVectorAsync(
            generator,
            "spring promo",
            NullLogger<CampaignTargetEmbeddingTextBuilderTests>.Instance,
            TestContext.Current.CancellationToken);

        vector.ToArray().Should().Equal(expected);
    }

    [Fact]
    public async Task GenerateSafeVectorAsync_FallsBackToDeterministicVector_WhenGeneratorIsNull()
    {
        const string text = "spring promo acme.com pricing";
        var expected = DeterministicEmbeddingHelper.GenerateDeterministicVector(text);

        var vector = await CampaignTargetEmbeddingTextBuilder.GenerateSafeVectorAsync(
            null,
            text,
            NullLogger<CampaignTargetEmbeddingTextBuilderTests>.Instance,
            TestContext.Current.CancellationToken);

        vector.ToArray().Should().Equal(expected);
    }

    [Fact]
    public async Task GenerateSafeVectorAsync_FallsBackToDeterministicVector_WhenGeneratorThrows()
    {
        const string text = "black friday promo";
        var expected = DeterministicEmbeddingHelper.GenerateDeterministicVector(text);

        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Gemini unavailable"));

        var vector = await CampaignTargetEmbeddingTextBuilder.GenerateSafeVectorAsync(
            generator,
            text,
            NullLogger<CampaignTargetEmbeddingTextBuilderTests>.Instance,
            TestContext.Current.CancellationToken);

        vector.ToArray().Should().Equal(expected);
    }

    [Fact]
    public async Task GenerateSafeVectorAsync_FallsBackToDeterministicVector_WhenGeneratorReturnsWrongDimensions()
    {
        const string text = "newsletter digest";
        var expected = DeterministicEmbeddingHelper.GenerateDeterministicVector(text);

        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(new GeneratedEmbeddings<Embedding<float>>([new Embedding<float>(new float[] { 1f, 2f })]));

        var vector = await CampaignTargetEmbeddingTextBuilder.GenerateSafeVectorAsync(
            generator,
            text,
            NullLogger<CampaignTargetEmbeddingTextBuilderTests>.Instance,
            TestContext.Current.CancellationToken);

        vector.ToArray().Should().Equal(expected);
    }

    [Fact]
    public async Task GenerateSafeVectorAsync_RethrowsOperationCanceledException()
    {
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        Func<Task> act = () => CampaignTargetEmbeddingTextBuilder.GenerateSafeVectorAsync(
            generator,
            "cancel test",
            NullLogger<CampaignTargetEmbeddingTextBuilderTests>.Instance,
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
