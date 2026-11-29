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

        var (expiresUnix, signature) = signer.Sign("contacts", tenantId, jobId, "contacts.csv");

        expiresUnix.Should().Be(BaseTime.Add(ExportDownloadSigner.DefaultTtl).ToUnixTimeSeconds());
        signature.Should().NotBeNullOrWhiteSpace();
        signer.Verify("contacts", tenantId, jobId, "contacts.csv", expiresUnix, signature).Should().BeTrue();
        signer.Verify("CONTACTS", tenantId, jobId, "contacts.csv", expiresUnix, signature).Should().BeTrue();
    }

    [Fact]
    public void Verify_ReturnsFalse_WhenExpired()
    {
        var clock = new TestTimeProvider(BaseTime);
        var signer = new ExportDownloadSigner(BuildConfig("unit-test-signing-key-value"), clock);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var (expiresUnix, signature) = signer.Sign("contacts", tenantId, jobId, "contacts.csv", TimeSpan.FromMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        signer.Verify("contacts", tenantId, jobId, "contacts.csv", expiresUnix, signature).Should().BeFalse();
    }

    [Fact]
    public void Verify_ReturnsFalse_WhenTampered()
    {
        var clock = new TestTimeProvider(BaseTime);
        var signer = new ExportDownloadSigner(BuildConfig("unit-test-signing-key-value"), clock);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var (expiresUnix, signature) = signer.Sign("contacts", tenantId, jobId, "contacts.csv");

        signer.Verify("segments", tenantId, jobId, "contacts.csv", expiresUnix, signature).Should().BeFalse();
        signer.Verify("", tenantId, jobId, "contacts.csv", expiresUnix, signature).Should().BeFalse();
        signer.Verify("contacts", Guid.NewGuid(), jobId, "contacts.csv", expiresUnix, signature).Should().BeFalse();
        signer.Verify("contacts", tenantId, Guid.NewGuid(), "contacts.csv", expiresUnix, signature).Should().BeFalse();
        signer.Verify("contacts", tenantId, jobId, "other.csv", expiresUnix, signature).Should().BeFalse();
        signer.Verify("contacts", tenantId, jobId, "contacts.csv", expiresUnix + 1, signature).Should().BeFalse();
        signer.Verify("contacts", tenantId, jobId, "contacts.csv", expiresUnix, signature + "x").Should().BeFalse();
        signer.Verify("contacts", Guid.Empty, jobId, "contacts.csv", expiresUnix, signature).Should().BeFalse();
        signer.Verify("contacts", tenantId, jobId, "contacts.csv", expiresUnix, null).Should().BeFalse();
    }

    [Fact]
    public void BuildDownloadUrl_ProducesVerifiableGatewayUrl_WithDevFallback()
    {
        var clock = new TestTimeProvider(BaseTime);
        var signer = new ExportDownloadSigner(BuildConfig(null), clock);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var url = signer.BuildDownloadUrl("analytics", tenantId, jobId, "campaign report.xlsx");

        url.Should().StartWith($"/api/exports/analytics/{jobId}/download?tenantId={tenantId}&fileName=campaign%20report.xlsx&expires=");
        var query = url[(url.IndexOf('?') + 1)..];
        var parts = query.Split('&').ToDictionary(p => p.Split('=')[0], p => p.Split('=')[1]);

        var expiresUnix = long.Parse(parts["expires"]);
        var signature = parts["sig"];
        var decodedFileName = Uri.UnescapeDataString(parts["fileName"]);

        signer.Verify("analytics", tenantId, jobId, decodedFileName, expiresUnix, signature).Should().BeTrue();
    }

    [Fact]
    public void Sign_ThrowsOnInvalidArguments()
    {
        var signer = new ExportDownloadSigner(BuildConfig("key"));
        var validId = Guid.NewGuid();

        var emptyArea = () => signer.Sign(" ", validId, validId, "a.csv");
        var nestedArea = () => signer.Sign("a/b", validId, validId, "a.csv");
        var emptyTenant = () => signer.Sign("contacts", Guid.Empty, validId, "a.csv");
        var emptyJob = () => signer.Sign("contacts", validId, Guid.Empty, "a.csv");
        var emptyFile = () => signer.Sign("contacts", validId, validId, " ");
        var nonPositiveTtl = () => signer.Sign("contacts", validId, validId, "a.csv", TimeSpan.Zero);

        emptyArea.Should().Throw<ArgumentException>();
        nestedArea.Should().Throw<ArgumentException>();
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
