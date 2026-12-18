namespace InboxHero.EmailTemplateService.Tests.Thumbnails;

public sealed class TemplateThumbnailWorkerTests : IDisposable
{
    private readonly EmailTemplateDbContext _dbContext;
    private readonly ITemplateStorageService _storageService = Substitute.For<ITemplateStorageService>();
    private readonly ITemplateThumbnailGenerator _thumbnailGenerator = Substitute.For<ITemplateThumbnailGenerator>();
    private readonly TemplateThumbnailQueue _queue = new();
    private readonly ILogger<TemplateThumbnailWorker> _logger = Substitute.For<ILogger<TemplateThumbnailWorker>>();
    private readonly ServiceProvider _serviceProvider;
    private readonly TemplateThumbnailWorker _sut;

    public TemplateThumbnailWorkerTests()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<EmailTemplateDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton(_storageService);
        services.AddSingleton(_thumbnailGenerator);

        _serviceProvider = services.BuildServiceProvider();
        _dbContext = _serviceProvider.GetRequiredService<EmailTemplateDbContext>();
        _sut = new TemplateThumbnailWorker(
            _queue,
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            _logger);
    }

    public void Dispose() => _serviceProvider.Dispose();

    [Fact]
    public async Task ProcessItemAsync_WhenValidTemplateAndHtml_ShouldGenerateSaveThumbnailAndMarkCompleted()
    {
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Campaign Template", "Subject", "Description");
        template.MarkContentUpdated();
        _dbContext.EmailTemplates.Add(template);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        _queue.TryEnqueue(tenantId, template.Id).Should().BeTrue();

        var html = "<html><body><h1>Hello World</h1></body></html>";
        var thumbnailBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        var expectedBlobPath = EmailTemplate.BuildThumbnailBlobPath(tenantId, template.Id);

        _storageService.GetHtmlAsync(tenantId, template.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(html));
        _thumbnailGenerator.GenerateThumbnailAsync(tenantId, html, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<byte[]?>(thumbnailBytes));
        _storageService.SaveThumbnailAsync(tenantId, template.Id, thumbnailBytes, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(expectedBlobPath));

        await _sut.ProcessItemAsync(tenantId, template.Id, TestContext.Current.CancellationToken);

        await _storageService.Received(1).SaveThumbnailAsync(tenantId, template.Id, thumbnailBytes, Arg.Any<CancellationToken>());
        await _dbContext.Entry(template).ReloadAsync(TestContext.Current.CancellationToken);
        template.ThumbnailBlobPath.Should().Be(expectedBlobPath);
        _queue.TryEnqueue(tenantId, template.Id).Should().BeTrue();
    }

    [Fact]
    public async Task ProcessItemAsync_WhenTemplateNotFound_ShouldMarkCompletedWithoutGenerating()
    {
        var tenantId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        _queue.TryEnqueue(tenantId, templateId).Should().BeTrue();

        await _sut.ProcessItemAsync(tenantId, templateId, TestContext.Current.CancellationToken);

        await _storageService.DidNotReceive().GetHtmlAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _thumbnailGenerator.DidNotReceive().GenerateThumbnailAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        _queue.TryEnqueue(tenantId, templateId).Should().BeTrue();
    }

    [Fact]
    public async Task ProcessItemAsync_WhenHtmlIsBlank_ShouldMarkCompletedWithoutGenerating()
    {
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Empty Template");
        _dbContext.EmailTemplates.Add(template);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        _queue.TryEnqueue(tenantId, template.Id).Should().BeTrue();
        _storageService.GetHtmlAsync(tenantId, template.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult("   "));

        await _sut.ProcessItemAsync(tenantId, template.Id, TestContext.Current.CancellationToken);

        await _thumbnailGenerator.DidNotReceive().GenerateThumbnailAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        _queue.TryEnqueue(tenantId, template.Id).Should().BeTrue();
    }

    [Fact]
    public async Task ProcessItemAsync_WhenGeneratorReturnsNull_ShouldNotSaveThumbnail()
    {
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Template");
        _dbContext.EmailTemplates.Add(template);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        _storageService.GetHtmlAsync(tenantId, template.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult("<html></html>"));
        _thumbnailGenerator.GenerateThumbnailAsync(tenantId, "<html></html>", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<byte[]?>(null));

        await _sut.ProcessItemAsync(tenantId, template.Id, TestContext.Current.CancellationToken);

        await _storageService.DidNotReceive().SaveThumbnailAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessItemAsync_WhenGeneratorThrows_ShouldCatchAndMarkCompleted()
    {
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Throwing Template");
        _dbContext.EmailTemplates.Add(template);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        _queue.TryEnqueue(tenantId, template.Id).Should().BeTrue();
        _storageService.GetHtmlAsync(tenantId, template.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult("<html></html>"));
        _thumbnailGenerator.GenerateThumbnailAsync(tenantId, "<html></html>", Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Boom"));

        await _sut.ProcessItemAsync(tenantId, template.Id, TestContext.Current.CancellationToken);

        _queue.TryEnqueue(tenantId, template.Id).Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_ShouldProcessEnqueuedItemAndStopOnCancellation()
    {
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Background Template");
        _dbContext.EmailTemplates.Add(template);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var processedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _storageService.GetHtmlAsync(tenantId, template.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult("<html><body>Hi</body></html>"));
        _thumbnailGenerator.GenerateThumbnailAsync(tenantId, "<html><body>Hi</body></html>", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                processedTcs.TrySetResult();
                return Task.FromResult<byte[]?>(null);
            });

        await _sut.StartAsync(TestContext.Current.CancellationToken);
        _queue.TryEnqueue(tenantId, template.Id).Should().BeTrue();

        await processedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await _sut.StopAsync(TestContext.Current.CancellationToken);

        await _thumbnailGenerator.Received(1)
            .GenerateThumbnailAsync(tenantId, "<html><body>Hi</body></html>", Arg.Any<CancellationToken>());
    }
}
