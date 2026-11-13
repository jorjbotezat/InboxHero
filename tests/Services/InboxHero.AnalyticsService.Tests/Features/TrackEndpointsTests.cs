using FluentAssertions;
using InboxHero.AnalyticsService.Features.Links.TrackClick;
using InboxHero.AnalyticsService.Features.Opens.TrackOpen;
using InboxHero.AnalyticsService.Infrastructure;
using InboxHero.Shared.Contracts.Analytics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace InboxHero.AnalyticsService.Tests.Features;

public sealed class TrackEndpointsTests
{
    private readonly ITrackingMetadataCache _trackingCache;
    private readonly ITrackingEventPublisher _trackingPublisher;
    private readonly TrackingUrlSigner _signer;

    public TrackEndpointsTests()
    {
        _trackingCache = Substitute.For<ITrackingMetadataCache>();
        _trackingPublisher = Substitute.For<ITrackingEventPublisher>();

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Analytics:TrackingSignatureSecret"] = "secret-tracking-key-for-endpoint-testing-12345"
            })
            .Build();

        var hostEnv = Substitute.For<IHostEnvironment>();
        hostEnv.EnvironmentName.Returns("Development");
        _signer = new TrackingUrlSigner(config, hostEnv);
    }

    [Fact]
    public async Task TrackOpenEndpoint_WithValidSignature_EnqueuesOpenEventAndReturnsGif()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var sig = _signer.ComputeOpenSignature(campaignId, contactId);

        _trackingCache.GetCampaignTenantIdAsync(campaignId, Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Guid>(tenantId));

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.UserAgent = "Mozilla/5.0";

        // Act
        var result = await TrackOpenEndpoint.HandleAsync(
            campaignId,
            contactId,
            sig,
            httpContext,
            _trackingCache,
            _trackingPublisher,
            _signer,
            NullLogger<TrackOpenEndpoint>.Instance);

        // Assert
        result.ContentType.Should().Be("image/gif");
        result.FileContents.Length.Should().BeGreaterThan(0);

        await _trackingPublisher.Received(1).EnqueueEventAsync(
            Arg.Is<AnalyticsEventIngested>(e =>
                e.CampaignId == campaignId &&
                e.ContactId == contactId &&
                e.TenantId == tenantId &&
                e.EventType == AnalyticsEventType.EmailOpened &&
                e.UserAgent == "Mozilla/5.0"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TrackOpenEndpoint_WithoutSignature_ReturnsGifWithoutEnqueuing()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var httpContext = new DefaultHttpContext();

        // Act
        var result = await TrackOpenEndpoint.HandleAsync(
            campaignId,
            contactId,
            null,
            httpContext,
            _trackingCache,
            _trackingPublisher,
            _signer,
            NullLogger<TrackOpenEndpoint>.Instance);

        // Assert
        result.ContentType.Should().Be("image/gif");

        await _trackingPublisher.DidNotReceive().EnqueueEventAsync(
            Arg.Any<AnalyticsEventIngested>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TrackClickEndpoint_WithValidSignature_EnqueuesClickAndRedirects()
    {
        // Arrange
        var linkId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var originalUrl = "https://myshop.example.com/item/123";
        var sig = _signer.ComputeClickSignature(linkId, campaignId, contactId);

        _trackingCache.GetLinkInfoAsync(linkId, Arg.Any<CancellationToken>())
            .Returns(new ValueTask<CachedLinkInfo?>(new CachedLinkInfo(linkId, campaignId, tenantId, originalUrl)));

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.UserAgent = "Safari/605";

        // Act
        var result = await TrackClickEndpoint.HandleAsync(
            linkId,
            campaignId,
            contactId,
            sig,
            httpContext,
            _trackingCache,
            _trackingPublisher,
            _signer);

        // Assert
        result.Result.Should().BeOfType<RedirectHttpResult>();
        var redirect = (RedirectHttpResult)result.Result;
        redirect.Url.Should().Be(originalUrl);
        redirect.Permanent.Should().BeFalse();

        await _trackingPublisher.Received(1).EnqueueEventAsync(
            Arg.Is<AnalyticsEventIngested>(e =>
                e.CampaignId == campaignId &&
                e.ContactId == contactId &&
                e.TenantId == tenantId &&
                e.LinkId == linkId &&
                e.Url == originalUrl &&
                e.EventType == AnalyticsEventType.LinkClicked &&
                e.UserAgent == "Safari/605"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TrackClickEndpoint_WithInvalidSignature_ReturnsBadRequest()
    {
        // Arrange
        var linkId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var httpContext = new DefaultHttpContext();

        // Act
        var result = await TrackClickEndpoint.HandleAsync(
            linkId,
            campaignId,
            contactId,
            "corrupt-signature",
            httpContext,
            _trackingCache,
            _trackingPublisher,
            _signer);

        // Assert
        result.Result.Should().BeOfType<BadRequest>();

        await _trackingPublisher.DidNotReceive().EnqueueEventAsync(
            Arg.Any<AnalyticsEventIngested>(),
            Arg.Any<CancellationToken>());
    }
}
