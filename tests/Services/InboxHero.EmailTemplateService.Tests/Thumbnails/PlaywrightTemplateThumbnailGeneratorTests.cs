namespace InboxHero.EmailTemplateService.Tests.Thumbnails;

public sealed class PlaywrightTemplateThumbnailGeneratorTests
{
    private static readonly byte[] ExpectedScreenshotBytes = [0x89, 0x50, 0x4E, 0x47];
    private static readonly IPAddress[] PublicIpAddresses = [IPAddress.Parse("93.184.216.34")];
    private static readonly IPAddress[] PrivateIpAddresses = [IPAddress.Parse("10.0.0.1")];

    private readonly IImageStorageService _imageStorage = Substitute.For<IImageStorageService>();
    private readonly ILogger<PlaywrightTemplateThumbnailGenerator> _logger = Substitute.For<ILogger<PlaywrightTemplateThumbnailGenerator>>();
    private readonly PlaywrightTemplateThumbnailGenerator _sut;

    public PlaywrightTemplateThumbnailGeneratorTests()
    {
        _sut = new PlaywrightTemplateThumbnailGenerator(
            _imageStorage,
            Options.Create(new ThumbnailGenerationOptions()),
            _logger);
    }

    [Fact]
    public async Task InlineTenantImagesAsync_WhenRelativeUrl_ShouldRewriteToDataUri()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var imageBytes = Encoding.UTF8.GetBytes("fake-png-content");
        var base64Bytes = Convert.ToBase64String(imageBytes);

        using var memoryStream = new MemoryStream(imageBytes);
        var streamResult = new ImageStreamResult(memoryStream, "image/png", $"{imageId}.png");

        _imageStorage.GetImageStreamAsync(tenantId, imageId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ImageStreamResult?>(streamResult));

        var html = $@"<div class=""banner""><img src=""/images/{tenantId}/{imageId}"" alt=""Logo"" /></div>";

        // Act
        var result = await _sut.InlineTenantImagesAsync(tenantId, html, TestContext.Current.CancellationToken);

        // Assert
        result.Should().Contain($@"src=""data:image/png;base64,{base64Bytes}""");
        result.Should().NotContain($@"/images/{tenantId}/{imageId}");
    }

    [Fact]
    public async Task InlineTenantImagesAsync_WhenAbsoluteApiUrl_ShouldRewriteToDataUri()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var imageBytes = new byte[] { 0x1, 0x2, 0x3, 0x4 };
        var base64Bytes = Convert.ToBase64String(imageBytes);

        using var memoryStream = new MemoryStream(imageBytes);
        var streamResult = new ImageStreamResult(memoryStream, "image/png", $"{imageId}.png");

        _imageStorage.GetImageStreamAsync(tenantId, imageId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ImageStreamResult?>(streamResult));

        var html = $@"<img src=""https://localhost:5001/api/images/{tenantId}/{imageId}"" style=""width:100%"" />";

        // Act
        var result = await _sut.InlineTenantImagesAsync(tenantId, html, TestContext.Current.CancellationToken);

        // Assert
        result.Should().Contain($@"src=""data:image/png;base64,{base64Bytes}""");
        result.Should().NotContain("https://localhost:5001");
    }

    [Fact]
    public async Task InlineTenantImagesAsync_WhenUrlHasQueryString_ShouldRewriteToDataUri()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var imageBytes = new byte[] { 0x10, 0x20, 0x30 };
        var base64Bytes = Convert.ToBase64String(imageBytes);

        using var memoryStream = new MemoryStream(imageBytes);
        var streamResult = new ImageStreamResult(memoryStream, "image/jpeg", $"{imageId}.jpg");

        _imageStorage.GetImageStreamAsync(tenantId, imageId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ImageStreamResult?>(streamResult));

        var html = $@"<img src=""/images/{tenantId}/{imageId}?v=638965000000000000"" />";

        // Act
        var result = await _sut.InlineTenantImagesAsync(tenantId, html, TestContext.Current.CancellationToken);

        // Assert
        result.Should().Contain($@"src=""data:image/jpeg;base64,{base64Bytes}""");
        result.Should().NotContain($@"/images/{tenantId}/{imageId}?v=");
    }

    [Fact]
    public async Task InlineTenantImagesAsync_WhenImageBelongsToDifferentTenant_ShouldNotInline()
    {
        // Arrange
        var currentTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var imageId = Guid.NewGuid();

        var html = $@"<img src=""/images/{otherTenantId}/{imageId}"" />";

        // Act
        var result = await _sut.InlineTenantImagesAsync(currentTenantId, html, TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(html);
        await _imageStorage.DidNotReceive().GetImageStreamAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InlineTenantImagesAsync_WhenImageNotFoundInStorage_ShouldLeaveOriginalSrc()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var imageId = Guid.NewGuid();

        _imageStorage.GetImageStreamAsync(tenantId, imageId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ImageStreamResult?>(null));

        var html = $@"<img src=""/images/{tenantId}/{imageId}"" />";

        // Act
        var result = await _sut.InlineTenantImagesAsync(tenantId, html, TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(html);
    }

    [Fact]
    public async Task InlineTenantImagesAsync_WhenNoImagesInHtml_ShouldReturnUnchanged()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var html = "<div><p>Plain text with no images</p></div>";

        // Act
        var result = await _sut.InlineTenantImagesAsync(tenantId, html, TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(html);
        await _imageStorage.DidNotReceive().GetImageStreamAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateThumbnailAsync_WhenDisabled_ShouldReturnNullWithoutInliningImages()
    {
        var sut = new PlaywrightTemplateThumbnailGenerator(
            _imageStorage,
            Options.Create(new ThumbnailGenerationOptions { Enabled = false }),
            _logger);
        var tenantId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var html = $@"<img src=""/images/{tenantId}/{imageId}"" />";

        var result = await sut.GenerateThumbnailAsync(tenantId, html, TestContext.Current.CancellationToken);

        result.Should().BeNull();
        await _imageStorage.DidNotReceive().GetImageStreamAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GenerateThumbnailAsync_WhenHtmlIsBlank_ShouldReturnNull(string blankHtml)
    {
        var result = await _sut.GenerateThumbnailAsync(Guid.NewGuid(), blankHtml, TestContext.Current.CancellationToken);

        result.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task InlineTenantImagesAsync_WhenHtmlIsBlank_ShouldReturnUnchanged(string blankHtml)
    {
        var result = await _sut.InlineTenantImagesAsync(Guid.NewGuid(), blankHtml, TestContext.Current.CancellationToken);

        result.Should().Be(blankHtml);
    }

    [Fact]
    public async Task InlineTenantImagesAsync_WhenDuplicateImageUrlsPresent_ShouldFetchOnceAndReplaceAll()
    {
        var tenantId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var imageBytes = new byte[] { 0x1, 0x2 };
        using var memoryStream = new MemoryStream(imageBytes);
        var streamResult = new ImageStreamResult(memoryStream, "   ", $"{imageId}.png");

        _imageStorage.GetImageStreamAsync(tenantId, imageId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ImageStreamResult?>(streamResult));

        var url = $"/images/{tenantId}/{imageId}";
        var html = $@"<img src=""{url}"" /><img src=""{url}"" />";

        var result = await _sut.InlineTenantImagesAsync(tenantId, html, TestContext.Current.CancellationToken);

        var expectedDataUri = $"data:image/png;base64,{Convert.ToBase64String(imageBytes)}";
        result.Should().Be($@"<img src=""{expectedDataUri}"" /><img src=""{expectedDataUri}"" />");
        await _imageStorage.Received(1).GetImageStreamAsync(tenantId, imageId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InlineTenantImagesAsync_WhenImageStorageThrows_ShouldKeepOriginalSrc()
    {
        var tenantId = Guid.NewGuid();
        var imageId = Guid.NewGuid();

        _imageStorage.GetImageStreamAsync(tenantId, imageId, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Blob read failure"));

        var html = $@"<img src=""/images/{tenantId}/{imageId}"" />";

        var result = await _sut.InlineTenantImagesAsync(tenantId, html, TestContext.Current.CancellationToken);

        result.Should().Be(html);
    }

    [Fact]
    public async Task GenerateThumbnailAsync_WhenEnabledAndValidHtml_ShouldLaunchChromiumRegisterRouteSetContentAndReturnScreenshot()
    {
        var tenantId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        using var memoryStream = new MemoryStream([0x4, 0x5]);
        _imageStorage.GetImageStreamAsync(tenantId, imageId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ImageStreamResult?>(new ImageStreamResult(memoryStream, "image/png", "logo.png")));

        var mocks = CreatePlaywrightMocks();
        var sut = CreateGenerator(
            mocks,
            new ThumbnailGenerationOptions
            {
                Enabled = true,
                BrowserExecutablePath = "/usr/bin/chromium",
                TimeoutMs = 5_000
            });

        var html = $@"<html><body><img src=""/images/{tenantId}/{imageId}"" /></body></html>";

        var result = await sut.GenerateThumbnailAsync(tenantId, html, TestContext.Current.CancellationToken);

        result.Should().BeEquivalentTo(ExpectedScreenshotBytes);
        await mocks.Chromium.Received(1).LaunchAsync(Arg.Is<BrowserTypeLaunchOptions>(o =>
            o.Headless == true
            && Math.Abs((o.Timeout ?? 0) - 5_000f) < 0.01f
            && o.ExecutablePath == "/usr/bin/chromium"));
        await mocks.Browser.Received(1).NewContextAsync(Arg.Is<BrowserNewContextOptions>(o =>
            o.JavaScriptEnabled == false
            && Math.Abs((o.DeviceScaleFactor ?? 0) - 1f) < 0.01f
            && o.ViewportSize != null
            && o.ViewportSize.Width == 600
            && o.ViewportSize.Height == 800));
        await mocks.Context.Received(1).RouteAsync("**/*", Arg.Any<Func<IRoute, Task>>());
        mocks.Page.Received(1).SetDefaultTimeout(5_000);
        await mocks.Page.Received(1).SetContentAsync(
            Arg.Is<string>(rendered => rendered.Contains("data:image/png;base64,", StringComparison.Ordinal)),
            Arg.Is<PageSetContentOptions>(o =>
                o.WaitUntil == WaitUntilState.Load
                && Math.Abs((o.Timeout ?? 0) - 5_000f) < 0.01f));
        await mocks.Page.Received(1).ScreenshotAsync(Arg.Is<PageScreenshotOptions>(o =>
            o.Type == ScreenshotType.Png
            && Math.Abs((o.Timeout ?? 0) - 5_000f) < 0.01f
            && o.Clip != null
            && Math.Abs(o.Clip.Width - 600f) < 0.01f
            && Math.Abs(o.Clip.Height - 800f) < 0.01f));
    }

    [Fact]
    public async Task GenerateThumbnailAsync_WhenTimeoutNonPositiveAndExecutablePathBlank_ShouldUseDefaultTimeoutAndNullExecutablePath()
    {
        var mocks = CreatePlaywrightMocks();
        var sut = CreateGenerator(
            mocks,
            new ThumbnailGenerationOptions
            {
                Enabled = true,
                BrowserExecutablePath = "   ",
                TimeoutMs = 0
            });

        var result = await sut.GenerateThumbnailAsync(
            Guid.NewGuid(),
            "<html><body><p>Hello</p></body></html>",
            TestContext.Current.CancellationToken);

        result.Should().BeEquivalentTo(ExpectedScreenshotBytes);
        await mocks.Chromium.Received(1).LaunchAsync(Arg.Is<BrowserTypeLaunchOptions>(o =>
            Math.Abs((o.Timeout ?? 0) - 15_000f) < 0.01f
            && o.ExecutablePath == null));
        mocks.Page.Received(1).SetDefaultTimeout(15_000);
    }

    [Fact]
    public async Task GenerateThumbnailAsync_WhenRouteInvokedWithPublicUrl_ShouldContinueRoute()
    {
        var route = CreateMockRoute("https://cdn.example.com/logo.png");
        var mocks = CreatePlaywrightMocks(route);
        var sut = CreateGenerator(
            mocks,
            dnsResolver: (_, _) => Task.FromResult(PublicIpAddresses));

        var result = await sut.GenerateThumbnailAsync(
            Guid.NewGuid(),
            "<html><body><img src=\"https://cdn.example.com/logo.png\" /></body></html>",
            TestContext.Current.CancellationToken);

        result.Should().BeEquivalentTo(ExpectedScreenshotBytes);
        await route.Received(1).ContinueAsync();
        await route.DidNotReceive().AbortAsync(Arg.Any<string?>());
    }

    [Theory]
    [InlineData("http://127.0.0.1/secret.png")]
    [InlineData("https://rebind.example.com/logo.png")]
    [InlineData("file:///etc/passwd")]
    public async Task GenerateThumbnailAsync_WhenRouteInvokedWithBlockedUrl_ShouldAbortRoute(string blockedUrl)
    {
        var route = CreateMockRoute(blockedUrl);
        var mocks = CreatePlaywrightMocks(route);
        var sut = CreateGenerator(
            mocks,
            dnsResolver: (_, _) => Task.FromResult(PrivateIpAddresses));

        var result = await sut.GenerateThumbnailAsync(
            Guid.NewGuid(),
            "<html><body><p>Blocked asset</p></body></html>",
            TestContext.Current.CancellationToken);

        result.Should().BeEquivalentTo(ExpectedScreenshotBytes);
        await route.Received(1).AbortAsync("blockedbyclient");
        await route.DidNotReceive().ContinueAsync();
    }

    [Fact]
    public async Task GenerateThumbnailAsync_WhenPlaywrightExceptionThrownDuringLaunch_ShouldReturnNull()
    {
        var mocks = CreatePlaywrightMocks();
        mocks.Chromium.LaunchAsync(Arg.Any<BrowserTypeLaunchOptions>())
            .ThrowsAsync(new PlaywrightException("Chromium executable not found"));
        var sut = CreateGenerator(mocks);

        var result = await sut.GenerateThumbnailAsync(
            Guid.NewGuid(),
            "<html><body><p>Hello</p></body></html>",
            TestContext.Current.CancellationToken);

        result.Should().BeNull();
    }

    [Fact]
    public async Task GenerateThumbnailAsync_WhenUnexpectedExceptionThrownDuringRender_ShouldReturnNull()
    {
        var mocks = CreatePlaywrightMocks();
        mocks.Page.ScreenshotAsync(Arg.Any<PageScreenshotOptions>())
            .ThrowsAsync(new InvalidOperationException("Unexpected rendering failure"));
        var sut = CreateGenerator(mocks);

        var result = await sut.GenerateThumbnailAsync(
            Guid.NewGuid(),
            "<html><body><p>Hello</p></body></html>",
            TestContext.Current.CancellationToken);

        result.Should().BeNull();
    }

    [Fact]
    public async Task GenerateThumbnailAsync_WhenCancelled_ShouldRethrowOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var mocks = CreatePlaywrightMocks();
        mocks.Chromium.LaunchAsync(Arg.Any<BrowserTypeLaunchOptions>())
            .ThrowsAsync(new OperationCanceledException(cts.Token));
        var sut = CreateGenerator(mocks);

        var act = async () => await sut.GenerateThumbnailAsync(
            Guid.NewGuid(),
            "<html><body><p>Hello</p></body></html>",
            cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    private PlaywrightTemplateThumbnailGenerator CreateGenerator(
        PlaywrightMocks mocks,
        ThumbnailGenerationOptions? options = null,
        Func<string, CancellationToken, Task<IPAddress[]>>? dnsResolver = null) =>
        new(
            _imageStorage,
            Options.Create(options ?? new ThumbnailGenerationOptions()),
            _logger,
            () => Task.FromResult(mocks.Playwright),
            dnsResolver);

    private static IRoute CreateMockRoute(string url)
    {
        var request = Substitute.For<IRequest>();
        request.Url.Returns(url);

        var route = Substitute.For<IRoute>();
        route.Request.Returns(request);
        return route;
    }

    private static PlaywrightMocks CreatePlaywrightMocks(IRoute? routeToInvoke = null)
    {
        var playwright = Substitute.For<IPlaywright>();
        var chromium = Substitute.For<IBrowserType>();
        var browser = Substitute.For<IBrowser>();
        var context = Substitute.For<IBrowserContext>();
        var page = Substitute.For<IPage>();

        playwright.Chromium.Returns(chromium);
        chromium.LaunchAsync(Arg.Any<BrowserTypeLaunchOptions>()).Returns(browser);
        browser.NewContextAsync(Arg.Any<BrowserNewContextOptions>()).Returns(context);
        context.NewPageAsync().Returns(page);

        Func<IRoute, Task>? registeredRouteHandler = null;
        context.RouteAsync(Arg.Any<string>(), Arg.Do<Func<IRoute, Task>>(handler => registeredRouteHandler = handler))
            .Returns(Task.FromResult(Substitute.For<IAsyncDisposable>()));

        page.SetContentAsync(Arg.Any<string>(), Arg.Any<PageSetContentOptions?>())
            .Returns(async _ =>
            {
                if (registeredRouteHandler is not null && routeToInvoke is not null)
                {
                    await registeredRouteHandler(routeToInvoke);
                }
            });

        page.ScreenshotAsync(Arg.Any<PageScreenshotOptions>()).Returns(ExpectedScreenshotBytes);

        return new PlaywrightMocks(playwright, chromium, browser, context, page);
    }

    private sealed record PlaywrightMocks(
        IPlaywright Playwright,
        IBrowserType Chromium,
        IBrowser Browser,
        IBrowserContext Context,
        IPage Page);
}
