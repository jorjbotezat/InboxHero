namespace InboxHero.EmailSendingService.Tests;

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
    public void Constructor_InDevelopmentWithoutSecret_SetsIsConfiguredFalse()
    {
        var signer = new TrackingUrlSigner(BuildConfig(null), BuildEnvironment(Environments.Development));

        signer.IsConfigured.Should().BeFalse();
    }

    [Fact]
    public void Constructor_InProductionWithSecret_ComputesDeterministicSignatures()
    {
        var signer = new TrackingUrlSigner(
            BuildConfig("production-shared-tracking-secret-12345"),
            BuildEnvironment(Environments.Production));
        var linkId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        signer.IsConfigured.Should().BeTrue();
        signer.ComputeOpenSignature(campaignId, contactId)
            .Should().NotBeNullOrWhiteSpace()
            .And.Be(signer.ComputeOpenSignature(campaignId, contactId));
        signer.ComputeClickSignature(linkId, campaignId, contactId)
            .Should().NotBeNullOrWhiteSpace()
            .And.Be(signer.ComputeClickSignature(linkId, campaignId, contactId));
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
