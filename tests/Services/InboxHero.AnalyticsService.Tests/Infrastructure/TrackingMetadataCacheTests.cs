using FluentAssertions;
using InboxHero.AnalyticsService.Domain;
using InboxHero.AnalyticsService.Infrastructure;
using InboxHero.AnalyticsService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InboxHero.AnalyticsService.Tests.Infrastructure;

public sealed class TrackingMetadataCacheTests : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly AnalyticsDbContext _dbContext;
    private readonly TrackingMetadataCache _cache;

    public TrackingMetadataCacheTests()
    {
        var services = new ServiceCollection();
        var dbName = $"AnalyticsDb_{Guid.NewGuid():N}";

        services.AddDbContext<AnalyticsDbContext>(options =>
            options.UseInMemoryDatabase(dbName));

#pragma warning disable EXTEXP0018 // HybridCache is in preview/evaluation
        services.AddHybridCache();
#pragma warning restore EXTEXP0018

        _serviceProvider = services.BuildServiceProvider();
        _dbContext = _serviceProvider.GetRequiredService<AnalyticsDbContext>();

        var hybridCache = _serviceProvider.GetRequiredService<HybridCache>();
        var scopeFactory = _serviceProvider.GetRequiredService<IServiceScopeFactory>();

        _cache = new TrackingMetadataCache(hybridCache, scopeFactory);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        _serviceProvider.Dispose();
    }

    [Fact]
    public async Task SetCampaignTenantIdAsync_PrewarmsCache_AndGetCampaignTenantIdAsyncReturnsCachedValue()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        // Act - prewarm without inserting in DB
        await _cache.SetCampaignTenantIdAsync(campaignId, tenantId, TestContext.Current.CancellationToken);

        // Assert
        var result = await _cache.GetCampaignTenantIdAsync(campaignId, TestContext.Current.CancellationToken);
        result.Should().Be(tenantId);
    }

    [Fact]
    public async Task GetCampaignTenantIdAsync_WhenNotPrewarmed_LoadsFromDatabase()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        _dbContext.CampaignSnapshots.Add(new CampaignSnapshot
        {
            Id = Guid.NewGuid(),
            CampaignId = campaignId,
            TenantId = tenantId,
            CampaignName = "Summer Sale",
            FromName = "Sender",
            FromEmail = "sender@example.com",
            Subject = "50% off",
            SegmentName = "All",
            SegmentCriteriaJson = "{}",
            HtmlTemplate = "<p>Test</p>",
            RecipientCount = 100,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _cache.GetCampaignTenantIdAsync(campaignId, TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(tenantId);
    }

    [Fact]
    public async Task GetCampaignTenantIdAsync_WhenNotFound_ReturnsEmptyAndDoesNotNegativeCache()
    {
        // Arrange
        var campaignId = Guid.NewGuid();

        // Act 1 - Misses DB
        var result1 = await _cache.GetCampaignTenantIdAsync(campaignId, TestContext.Current.CancellationToken);
        result1.Should().Be(Guid.Empty);

        // Act 2 - Later DB gets populated
        var tenantId = Guid.NewGuid();
        _dbContext.CampaignSnapshots.Add(new CampaignSnapshot
        {
            Id = Guid.NewGuid(),
            CampaignId = campaignId,
            TenantId = tenantId,
            CampaignName = "Delayed Insert",
            FromName = "Sender",
            FromEmail = "sender@example.com",
            Subject = "Subject",
            SegmentName = "All",
            SegmentCriteriaJson = "{}",
            HtmlTemplate = "<p>Test</p>",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act 3 - Subsequent call finds the newly inserted record because Guid.Empty was not cached
        var result2 = await _cache.GetCampaignTenantIdAsync(campaignId, TestContext.Current.CancellationToken);
        result2.Should().Be(tenantId);
    }

    [Fact]
    public async Task SetLinkInfoAsync_PrewarmsCache_AndGetLinkInfoAsyncReturnsCachedValue()
    {
        // Arrange
        var linkId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var originalUrl = "https://example.com/shop";

        var linkInfo = new CachedLinkInfo(linkId, campaignId, tenantId, originalUrl);

        // Act
        await _cache.SetLinkInfoAsync(linkInfo, TestContext.Current.CancellationToken);

        // Assert
        var result = await _cache.GetLinkInfoAsync(linkId, TestContext.Current.CancellationToken);
        result.Should().NotBeNull();
        result.LinkId.Should().Be(linkId);
        result.CampaignId.Should().Be(campaignId);
        result.TenantId.Should().Be(tenantId);
        result.OriginalUrl.Should().Be(originalUrl);
    }

    [Fact]
    public async Task GetLinkInfoAsync_WhenNotPrewarmed_LoadsFromDatabase()
    {
        // Arrange
        var linkId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var originalUrl = "https://example.com/deal";

        _dbContext.CampaignLinks.Add(new CampaignLink(linkId, tenantId, campaignId, originalUrl, 0));
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _cache.GetLinkInfoAsync(linkId, TestContext.Current.CancellationToken);

        // Assert
        result.Should().NotBeNull();
        result.LinkId.Should().Be(linkId);
        result.CampaignId.Should().Be(campaignId);
        result.TenantId.Should().Be(tenantId);
        result.OriginalUrl.Should().Be(originalUrl);
    }
}
