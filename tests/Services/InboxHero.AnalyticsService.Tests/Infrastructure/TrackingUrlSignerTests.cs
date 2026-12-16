namespace InboxHero.AnalyticsService.Tests.Infrastructure;

public sealed class TrackingUrlSignerTests
{
    [Theory]
    [InlineData("Production", null)]
    [InlineData("Production", "")]
    [InlineData("Production", "   ")]
    [InlineData("Staging", null)]
    public void Constructor_ThrowsInvalidOperationException_InNonDevelopment_WhenSecretMissing(
        string environmentName,
        string? secret)
    {
        var act = () => new TrackingUrlSigner(BuildConfig(secret), BuildEnvironment(environmentName));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*{TrackingUrlSigner.ConfigurationKey}*");
    }

    [Fact]
    public void Constructor_InDevelopmentWithoutSecret_SetsIsConfiguredFalse_AndVerifyReturnsFalse()
    {
        var signer = new TrackingUrlSigner(BuildConfig(null), BuildEnvironment(Environments.Development));
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        signer.IsConfigured.Should().BeFalse();

        var emptyKeySig = signer.ComputeOpenSignature(campaignId, contactId);
        signer.VerifyOpenSignature(campaignId, contactId, emptyKeySig).Should().BeFalse();
        signer.Verify("payload", string.Empty).Should().BeFalse();
    }

    [Fact]
    public void ComputeAndVerify_InProductionWithSecret_SucceedsAndRejectsTampering()
    {
        var signer = new TrackingUrlSigner(
            BuildConfig("production-tracking-signature-secret-12345"),
            BuildEnvironment(Environments.Production));
        var linkId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        signer.IsConfigured.Should().BeTrue();

        var openSig = signer.ComputeOpenSignature(campaignId, contactId);
        var clickSig = signer.ComputeClickSignature(linkId, campaignId, contactId);

        signer.VerifyOpenSignature(campaignId, contactId, openSig).Should().BeTrue();
        signer.VerifyOpenSignature(campaignId, Guid.NewGuid(), openSig).Should().BeFalse();
        signer.VerifyClickSignature(linkId, campaignId, contactId, clickSig).Should().BeTrue();
        signer.VerifyClickSignature(Guid.NewGuid(), campaignId, contactId, clickSig).Should().BeFalse();
    }

    private static IConfiguration BuildConfig(string? secret)
    {
        var values = new Dictionary<string, string?>();
        if (secret is not null)
        {
            values[TrackingUrlSigner.ConfigurationKey] = secret;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static IHostEnvironment BuildEnvironment(string environmentName)
    {
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(environmentName);
        return env;
    }
}
