using FluentAssertions;
using InboxHero.EmailTemplateService.Domain;
using InboxHero.EmailTemplateService.EventHandlers;
using InboxHero.EmailTemplateService.Events;
using InboxHero.EmailTemplateService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.EmailTemplateService.Tests.EventHandlers;

public sealed class EmailTemplateContentUpdatedDomainEventHandlerTests
{
    private readonly EmailTemplateDbContext _dbContext;
    private readonly ITemplateStorageService _storageService = Substitute.For<ITemplateStorageService>();
    private readonly ITemplateThumbnailGenerator _thumbnailGenerator = Substitute.For<ITemplateThumbnailGenerator>();
    private readonly ILogger<EmailTemplateContentUpdatedDomainEventHandler> _logger = Substitute.For<ILogger<EmailTemplateContentUpdatedDomainEventHandler>>();
    private readonly EmailTemplateContentUpdatedDomainEventHandler _sut;

    public EmailTemplateContentUpdatedDomainEventHandlerTests()
    {
        var options = new DbContextOptionsBuilder<EmailTemplateDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _dbContext = new EmailTemplateDbContext(options);

        _sut = new EmailTemplateContentUpdatedDomainEventHandler(
            _dbContext,
            _storageService,
            _thumbnailGenerator,
            _logger);
    }

    [Fact]
    public async Task Handle_WhenValidContentUpdated_ShouldGenerateAndSaveThumbnailAndUpdateTemplate()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Campaign Template", "Subject", "Description");
        template.MarkContentUpdated();
        _dbContext.EmailTemplates.Add(template);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var html = "<html><body><h1>Hello World</h1></body></html>";
        var thumbnailBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }; // PNG header magic bytes
        var expectedBlobPath = EmailTemplate.BuildThumbnailBlobPath(tenantId, template.Id);

        _storageService.GetHtmlAsync(tenantId, template.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(html));

        _thumbnailGenerator.GenerateThumbnailAsync(tenantId, html, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<byte[]?>(thumbnailBytes));

        _storageService.SaveThumbnailAsync(tenantId, template.Id, thumbnailBytes, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(expectedBlobPath));

        var domainEvent = new EmailTemplateContentUpdatedDomainEvent(template);

        // Act
        await _sut.Handle(domainEvent, CancellationToken.None);

        // Assert
        await _storageService.Received(1).GetHtmlAsync(tenantId, template.Id, Arg.Any<CancellationToken>());
        await _thumbnailGenerator.Received(1).GenerateThumbnailAsync(tenantId, html, Arg.Any<CancellationToken>());
        await _storageService.Received(1).SaveThumbnailAsync(tenantId, template.Id, thumbnailBytes, Arg.Any<CancellationToken>());

        var updatedTemplate = await _dbContext.EmailTemplates
            .FirstOrDefaultAsync(t => t.Id == template.Id && t.TenantId == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        updatedTemplate.Should().NotBeNull();
        updatedTemplate.ThumbnailBlobPath.Should().Be(expectedBlobPath);
    }

    [Fact]
    public async Task Handle_WhenTemplateNotFound_ShouldLogWarningAndReturnWithoutAction()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        var domainEvent = new EmailTemplateContentUpdatedDomainEvent
        {
            TenantId = tenantId,
            Id = templateId,
            OccurredOnUtc = DateTime.UtcNow
        };

        // Act
        await _sut.Handle(domainEvent, CancellationToken.None);

        // Assert
        await _storageService.DidNotReceive().GetHtmlAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _thumbnailGenerator.DidNotReceive().GenerateThumbnailAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _storageService.DidNotReceive().SaveThumbnailAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenHtmlIsEmpty_ShouldNotGenerateOrSaveThumbnail()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Empty Template");
        _dbContext.EmailTemplates.Add(template);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        _storageService.GetHtmlAsync(tenantId, template.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(string.Empty));

        var domainEvent = new EmailTemplateContentUpdatedDomainEvent(template);

        // Act
        await _sut.Handle(domainEvent, CancellationToken.None);

        // Assert
        await _thumbnailGenerator.DidNotReceive().GenerateThumbnailAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _storageService.DidNotReceive().SaveThumbnailAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>());

        var dbTemplate = await _dbContext.EmailTemplates
            .FirstOrDefaultAsync(t => t.Id == template.Id && t.TenantId == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        dbTemplate!.ThumbnailBlobPath.Should().BeNull();
    }

    [Fact]
    public async Task Handle_WhenThumbnailGeneratorReturnsNull_ShouldNotSaveThumbnail()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Complex Template");
        _dbContext.EmailTemplates.Add(template);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var html = "<html><body>Some content</body></html>";
        _storageService.GetHtmlAsync(tenantId, template.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(html));

        _thumbnailGenerator.GenerateThumbnailAsync(tenantId, html, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<byte[]?>(null));

        var domainEvent = new EmailTemplateContentUpdatedDomainEvent(template);

        // Act
        await _sut.Handle(domainEvent, CancellationToken.None);

        // Assert
        await _storageService.DidNotReceive().SaveThumbnailAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>());

        var dbTemplate = await _dbContext.EmailTemplates
            .FirstOrDefaultAsync(t => t.Id == template.Id && t.TenantId == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        dbTemplate!.ThumbnailBlobPath.Should().BeNull();
    }
}
