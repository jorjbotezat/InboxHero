using FluentAssertions;

using InboxHero.Shared.Exports;

using Microsoft.Extensions.Configuration;

using Xunit;

namespace InboxHero.Shared.Tests.Exports;

public sealed class ExportDownloadSignerTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SignAndVerify_Succeeds_WithinTtl()
    {
        var clock = new TestTimeProvider(BaseTime);
        var signer = new ExportDownloadSigner(BuildConfig("unit-test-signing-key-value"), clock);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var (expiresUnix, signature) = signer.Sign(tenantId, jobId, "contacts.csv");

        expiresUnix.Should().Be(BaseTime.Add(ExportDownloadSigner.DefaultTtl).ToUnixTimeSeconds());
        signature.Should().NotBeNullOrWhiteSpace();
        signer.Verify(tenantId, jobId, "contacts.csv", expiresUnix, signature).Should().BeTrue();
    }

    [Fact]
    public void Verify_ReturnsFalse_WhenExpired()
    {
        var clock = new TestTimeProvider(BaseTime);
        var signer = new ExportDownloadSigner(BuildConfig("unit-test-signing-key-value"), clock);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var (expiresUnix, signature) = signer.Sign(tenantId, jobId, "contacts.csv", TimeSpan.FromMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        signer.Verify(tenantId, jobId, "contacts.csv", expiresUnix, signature).Should().BeFalse();
    }

    [Fact]
    public void Verify_ReturnsFalse_WhenTampered()
    {
        var clock = new TestTimeProvider(BaseTime);
        var signer = new ExportDownloadSigner(BuildConfig("unit-test-signing-key-value"), clock);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var (expiresUnix, signature) = signer.Sign(tenantId, jobId, "contacts.csv");

        signer.Verify(Guid.NewGuid(), jobId, "contacts.csv", expiresUnix, signature).Should().BeFalse();
        signer.Verify(tenantId, Guid.NewGuid(), "contacts.csv", expiresUnix, signature).Should().BeFalse();
        signer.Verify(tenantId, jobId, "other.csv", expiresUnix, signature).Should().BeFalse();
        signer.Verify(tenantId, jobId, "contacts.csv", expiresUnix + 1, signature).Should().BeFalse();
        signer.Verify(tenantId, jobId, "contacts.csv", expiresUnix, signature + "x").Should().BeFalse();
        signer.Verify(Guid.Empty, jobId, "contacts.csv", expiresUnix, signature).Should().BeFalse();
        signer.Verify(tenantId, jobId, "contacts.csv", expiresUnix, null).Should().BeFalse();
    }

    [Fact]
    public void BuildQueryString_ProducesVerifiableParameters_WithDevFallback()
    {
        var clock = new TestTimeProvider(BaseTime);
        var signer = new ExportDownloadSigner(BuildConfig(null), clock);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var query = signer.BuildQueryString(tenantId, jobId, "report.xlsx");

        query.Should().StartWith("expires=").And.Contain("&sig=");
        var parts = query.Split('&');
        var expiresUnix = long.Parse(parts[0]["expires=".Length..]);
        var signature = parts[1]["sig=".Length..];

        signer.Verify(tenantId, jobId, "report.xlsx", expiresUnix, signature).Should().BeTrue();
    }

    [Fact]
    public void Sign_ThrowsOnInvalidArguments()
    {
        var signer = new ExportDownloadSigner(BuildConfig("key"));
        var validId = Guid.NewGuid();

        var emptyTenant = () => signer.Sign(Guid.Empty, validId, "a.csv");
        var emptyJob = () => signer.Sign(validId, Guid.Empty, "a.csv");
        var emptyFile = () => signer.Sign(validId, validId, " ");
        var nonPositiveTtl = () => signer.Sign(validId, validId, "a.csv", TimeSpan.Zero);

        emptyTenant.Should().Throw<ArgumentException>();
        emptyJob.Should().Throw<ArgumentException>();
        emptyFile.Should().Throw<ArgumentException>();
        nonPositiveTtl.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static IConfiguration BuildConfig(string? secret)
    {
        var values = new Dictionary<string, string?>();
        if (secret is not null)
        {
            values[ExportDownloadSigner.ConfigurationKey] = secret;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
