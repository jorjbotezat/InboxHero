namespace InboxHero.EmailTemplateService.Tests.Features.Templates;

public sealed class UploadTemplateContentHandlerTests : IDisposable
{
    private readonly EmailTemplateDbContext _dbContext;
    private readonly ITemplateStorageService _storageService = Substitute.For<ITemplateStorageService>();
    private readonly ITemplateThumbnailQueue _thumbnailQueue = Substitute.For<ITemplateThumbnailQueue>();
    private readonly UploadTemplateContentHandler _sut;

    public UploadTemplateContentHandlerTests()
    {
        var options = new DbContextOptionsBuilder<EmailTemplateDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _dbContext = new EmailTemplateDbContext(options);
        _sut = new UploadTemplateContentHandler(
            _dbContext,
            _storageService,
            _thumbnailQueue,
            NullLogger<UploadTemplateContentHandler>.Instance);
    }

    public void Dispose() => _dbContext.Dispose();

    [Fact]
    public async Task Handle_WhenTemplateNotFound_ShouldThrowNotFoundExceptionAndNotEnqueue()
    {
        var command = new UploadTemplateContentCommand(Guid.NewGuid(), Guid.NewGuid(), "<p>Hi</p>", null);

        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<NotFoundException>();
        _thumbnailQueue.DidNotReceive().TryEnqueue(Arg.Any<Guid>(), Arg.Any<Guid>());
    }

    [Fact]
    public async Task Handle_WhenHtmlAndDesignJsonProvided_ShouldSaveBothEnableVisualAndEnqueueThumbnail()
    {
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Newsletter");
        _dbContext.EmailTemplates.Add(template);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var command = new UploadTemplateContentCommand(tenantId, template.Id, "<h1>Hi</h1>", """{"body":{}}""");

        await _sut.Handle(command, TestContext.Current.CancellationToken);

        await _storageService.Received(1).SaveHtmlAsync(tenantId, template.Id, "<h1>Hi</h1>", Arg.Any<CancellationToken>());
        await _storageService.Received(1).SaveDesignJsonAsync(tenantId, template.Id, """{"body":{}}""", Arg.Any<CancellationToken>());
        template.HasContent.Should().BeTrue();
        template.DesignJsonBlobPath.Should().NotBeNull();
        template.DomainEvents.Should().Contain(e => e is EmailTemplateContentUpdatedDomainEvent);
        _thumbnailQueue.Received(1).TryEnqueue(tenantId, template.Id);
    }

    [Fact]
    public async Task Handle_WhenDesignJsonClearedOnVisualTemplate_ShouldDeleteDesignJsonAndEnqueueThumbnail()
    {
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateVisual(tenantId, "Visual Newsletter");
        _dbContext.EmailTemplates.Add(template);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var command = new UploadTemplateContentCommand(tenantId, template.Id, "<p>Plain</p>", null);

        await _sut.Handle(command, TestContext.Current.CancellationToken);

        await _storageService.Received(1).SaveHtmlAsync(tenantId, template.Id, "<p>Plain</p>", Arg.Any<CancellationToken>());
        await _storageService.Received(1).DeleteDesignJsonAsync(tenantId, template.Id, Arg.Any<CancellationToken>());
        template.HasContent.Should().BeTrue();
        template.DesignJsonBlobPath.Should().BeNull();
        _thumbnailQueue.Received(1).TryEnqueue(tenantId, template.Id);
    }
}
