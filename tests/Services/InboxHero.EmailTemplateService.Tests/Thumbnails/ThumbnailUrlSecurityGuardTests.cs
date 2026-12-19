namespace InboxHero.EmailTemplateService.Tests.Thumbnails;

public sealed class ThumbnailUrlSecurityGuardTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("about:blank", true)]
    [InlineData("ABOUT:BLANK", true)]
    [InlineData("data:image/png;base64,iVBORw0KGgo=", true)]
    [InlineData("data:image/jpeg;base64,/9j/4AAQ=", true)]
    [InlineData("data:text/html,<script>alert(1)</script>", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("ftp://example.com/image.png", false)]
    [InlineData("not-a-valid-url", false)]
    [InlineData("https://cdn.example.com/logo.png", true)]
    [InlineData("http://assets.example.org/banner.jpg", true)]
    [InlineData("http://localhost/logo.png", false)]
    [InlineData("https://sub.localhost/logo.png", false)]
    [InlineData("http://printer.local/logo.png", false)]
    [InlineData("http://metadata.google.internal/computeMetadata/v1/", false)]
    [InlineData("http://127.0.0.1/logo.png", false)]
    [InlineData("http://10.0.0.5/logo.png", false)]
    [InlineData("http://100.64.1.1/logo.png", false)]
    [InlineData("http://169.254.169.254/latest/meta-data/", false)]
    [InlineData("http://172.16.0.1/logo.png", false)]
    [InlineData("http://192.168.1.10/logo.png", false)]
    [InlineData("http://0.0.0.0/logo.png", false)]
    [InlineData("http://[::1]/logo.png", false)]
    [InlineData("http://[::]/logo.png", false)]
    [InlineData("http://[fc00::1]/logo.png", false)]
    [InlineData("http://[fe80::1]/logo.png", false)]
    [InlineData("https://93.184.216.34/logo.png", true)]
    public void IsAllowedRequestUrl_ShouldValidateSchemeHostAndIpLiterals(string? url, bool expected)
    {
        var result = ThumbnailUrlSecurityGuard.IsAllowedRequestUrl(url);

        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("0.0.0.1", true)]
    [InlineData("10.0.0.1", true)]
    [InlineData("100.64.0.1", true)]
    [InlineData("100.127.255.254", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.255", true)]
    [InlineData("192.168.1.1", true)]
    [InlineData("::", true)]
    [InlineData("::1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData("::ffff:169.254.169.254", true)]
    [InlineData("fc00::1", true)]
    [InlineData("fd12:3456:789a::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("ff02::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("100.63.255.255", false)]
    [InlineData("100.128.0.1", false)]
    [InlineData("172.15.255.255", false)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.167.1.1", false)]
    [InlineData("::ffff:8.8.8.8", false)]
    [InlineData("2606:4700:4700::1111", false)]
    public void IsBlockedIpAddress_ShouldDetectPrivateLoopbackLinkLocalAndMulticastRanges(string ipText, bool expectedBlocked)
    {
        var ip = IPAddress.Parse(ipText);

        var result = ThumbnailUrlSecurityGuard.IsBlockedIpAddress(ip);

        result.Should().Be(expectedBlocked);
    }

    [Fact]
    public async Task IsAllowedUrlWithDnsAsync_WhenNonHttpAllowedUrls_ShouldAllowWithoutDnsLookup()
    {
        var dnsCalled = false;
        Task<IPAddress[]> Resolver(string _, CancellationToken __)
        {
            dnsCalled = true;
            return Task.FromResult(Array.Empty<IPAddress>());
        }

        var blankAllowed = await ThumbnailUrlSecurityGuard.IsAllowedUrlWithDnsAsync(
            "about:blank", Resolver, TestContext.Current.CancellationToken);
        var dataAllowed = await ThumbnailUrlSecurityGuard.IsAllowedUrlWithDnsAsync(
            "data:image/png;base64,abc", Resolver, TestContext.Current.CancellationToken);

        blankAllowed.Should().BeTrue();
        dataAllowed.Should().BeTrue();
        dnsCalled.Should().BeFalse();
    }

    [Fact]
    public async Task IsAllowedUrlWithDnsAsync_WhenHostResolvesToPublicIp_ShouldReturnTrue()
    {
        static Task<IPAddress[]> Resolver(string _, CancellationToken __) =>
            Task.FromResult<IPAddress[]>([IPAddress.Parse("93.184.216.34")]);

        var allowed = await ThumbnailUrlSecurityGuard.IsAllowedUrlWithDnsAsync(
            "https://cdn.example.com/logo.png",
            Resolver,
            TestContext.Current.CancellationToken);

        allowed.Should().BeTrue();
    }

    [Fact]
    public async Task IsAllowedUrlWithDnsAsync_WhenAnyResolvedIpIsBlocked_ShouldReturnFalse()
    {
        static Task<IPAddress[]> Resolver(string _, CancellationToken __) =>
            Task.FromResult<IPAddress[]>([IPAddress.Parse("93.184.216.34"), IPAddress.Parse("10.0.0.1")]);

        var allowed = await ThumbnailUrlSecurityGuard.IsAllowedUrlWithDnsAsync(
            "https://rebind.example.com/logo.png",
            Resolver,
            TestContext.Current.CancellationToken);

        allowed.Should().BeFalse();
    }

    [Fact]
    public async Task IsAllowedUrlWithDnsAsync_WhenDnsFailsOrReturnsEmpty_ShouldFailClosed()
    {
        static Task<IPAddress[]> EmptyResolver(string _, CancellationToken __) =>
            Task.FromResult(Array.Empty<IPAddress>());

        static Task<IPAddress[]> FailingResolver(string _, CancellationToken __) =>
            throw new SocketException((int)SocketError.HostNotFound);

        var emptyAllowed = await ThumbnailUrlSecurityGuard.IsAllowedUrlWithDnsAsync(
            "https://empty.example.com/a.png",
            EmptyResolver,
            TestContext.Current.CancellationToken);
        var failedAllowed = await ThumbnailUrlSecurityGuard.IsAllowedUrlWithDnsAsync(
            "https://missing.example.com/a.png",
            FailingResolver,
            TestContext.Current.CancellationToken);

        emptyAllowed.Should().BeFalse();
        failedAllowed.Should().BeFalse();
    }

    [Theory]
    [InlineData(null, "(empty)")]
    [InlineData("   ", "(empty)")]
    [InlineData("data:image/png;base64,secret", "data-uri")]
    [InlineData("https://cdn.example.com/path?token=secret", "https://cdn.example.com")]
    [InlineData("not a url", "(invalid-url)")]
    public void DescribeHostForLog_ShouldRedactSensitiveParts(string? url, string expected)
    {
        var result = ThumbnailUrlSecurityGuard.DescribeHostForLog(url);

        result.Should().Be(expected);
    }
}
