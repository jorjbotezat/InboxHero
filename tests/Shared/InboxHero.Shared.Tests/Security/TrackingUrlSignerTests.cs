namespace InboxHero.Shared.Tests.Security;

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
        signer.IpHashKey.Should().BeNull();

        var emptyKeySig = signer.ComputeOpenSignature(campaignId, contactId);
        signer.VerifyOpenSignature(campaignId, contactId, emptyKeySig).Should().BeFalse();
        signer.Verify("payload", string.Empty).Should().BeFalse();
    }

    [Fact]
    public void Constructor_WithIpHashSecret_PopulatesIpHashKeyBytes()
    {
        var signer = new TrackingUrlSigner(
            BuildConfig("tracking-secret", "ip-hash-secret"),
            BuildEnvironment(Environments.Production));

        signer.IpHashKey.Should().BeEquivalentTo(Encoding.UTF8.GetBytes("ip-hash-secret"));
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

        openSig.Should().NotContain("+").And.NotContain("/").And.NotContain("=");
        clickSig.Should().NotContain("+").And.NotContain("/").And.NotContain("=");

        signer.VerifyOpenSignature(campaignId, contactId, openSig).Should().BeTrue();
        signer.VerifyOpenSignature(campaignId, Guid.NewGuid(), openSig).Should().BeFalse();
        signer.VerifyClickSignature(linkId, campaignId, contactId, clickSig).Should().BeTrue();
        signer.VerifyClickSignature(Guid.NewGuid(), campaignId, contactId, clickSig).Should().BeFalse();
    }

    [Fact]
    public void Compute_MatchesExpectedBase64UrlHmacSha256()
    {
        const string secret = "shared-signing-secret";
        const string payload = "00000000-0000-0000-0000-000000000001:00000000-0000-0000-0000-000000000002";
        var signer = new TrackingUrlSigner(BuildConfig(secret), BuildEnvironment(Environments.Production));

        var expectedHash = System.Security.Cryptography.HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(payload));
        var legacyBase64Url = Convert.ToBase64String(expectedHash)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        signer.Compute(payload).Should().Be(legacyBase64Url);
    }

    private static IConfiguration BuildConfig(string? secret, string? ipHashSecret = null)
    {
        var values = new Dictionary<string, string?>();
        if (secret is not null)
        {
            values[TrackingUrlSigner.ConfigurationKey] = secret;
        }

        if (ipHashSecret is not null)
        {
            values[TrackingUrlSigner.IpHashConfigurationKey] = ipHashSecret;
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
