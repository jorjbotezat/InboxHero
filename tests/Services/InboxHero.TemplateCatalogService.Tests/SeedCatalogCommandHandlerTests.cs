using FluentAssertions;
using InboxHero.TemplateCatalogService.Domain;
using InboxHero.TemplateCatalogService.Features.Catalog.Seed;
using InboxHero.TemplateCatalogService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using Xunit;

namespace InboxHero.TemplateCatalogService.Tests;

public class SeedCatalogCommandHandlerTests
{
    private readonly ICatalogStorageService _storageService = Substitute.For<ICatalogStorageService>();
    private readonly IHostEnvironment _hostEnvironment = Substitute.For<IHostEnvironment>();

    private static TemplateCatalogDbContext CreateInMemoryDbContext()
    {
        var options = new DbContextOptionsBuilder<TemplateCatalogDbContext>()
            .UseInMemoryDatabase(databaseName: $"TemplateCatalogDb_{Guid.NewGuid()}")
            .Options;

        return new TemplateCatalogDbContext(options);
    }

    [Fact]
    public async Task Handle_FirstRun_SeedsAllStarterTemplatesAndUploadsToBlobStorage()
    {
        // Arrange
        using var dbContext = CreateInMemoryDbContext();
        _hostEnvironment.ContentRootPath.Returns(AppContext.BaseDirectory);

        var handler = new SeedCatalogCommandHandler(dbContext, _storageService, _hostEnvironment);

        // Act
        var response = await handler.Handle(new SeedCatalogCommand(), CancellationToken.None);

        // Assert
        response.SeededCount.Should().Be(5);
        response.Slugs.Should().Contain(new[]
        {
            "welcome-onboarding",
            "product-launch",
            "monthly-newsletter",
            "seasonal-promotion",
            "webinar-invitation"
        });

        var templates = await dbContext.CatalogTemplates.ToListAsync(cancellationToken: TestContext.Current.CancellationToken);
        templates.Should().HaveCount(5);
        templates.Should().OnlyContain(t => t.HasContent && t.IsActive);

        // Verify storage uploads were called for all 5 templates
        await _storageService.Received(5).SaveHtmlAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _storageService.Received(5).SaveDesignJsonAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_RepeatedInvocations_IsIdempotentWithoutDuplicatingRecords()
    {
        // Arrange
        using var dbContext = CreateInMemoryDbContext();
        _hostEnvironment.ContentRootPath.Returns(AppContext.BaseDirectory);

        var handler = new SeedCatalogCommandHandler(dbContext, _storageService, _hostEnvironment);

        // Act - First run
        var firstResponse = await handler.Handle(new SeedCatalogCommand(), CancellationToken.None);

        // Act - Second run
        var secondResponse = await handler.Handle(new SeedCatalogCommand(), CancellationToken.None);

        // Assert
        firstResponse.SeededCount.Should().Be(5);
        secondResponse.SeededCount.Should().Be(5);

        var totalCount = await dbContext.CatalogTemplates.CountAsync(cancellationToken: TestContext.Current.CancellationToken);
        totalCount.Should().Be(5, "repeated seed execution must not insert duplicate records");
    }
}
