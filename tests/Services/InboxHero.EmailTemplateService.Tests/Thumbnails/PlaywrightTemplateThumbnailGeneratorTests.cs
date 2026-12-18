namespace InboxHero.EmailTemplateService.Tests.Thumbnails;

public sealed class PlaywrightTemplateThumbnailGeneratorTests
{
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
}
