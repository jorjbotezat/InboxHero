namespace InboxHero.AnalyticsService.Tests.Grpc;

public sealed class TrackingSimulationGrpcServiceTests
{
    private readonly ITrackingMetadataCache _trackingCache;
    private readonly ITrackingEventPublisher _trackingPublisher;
    private readonly TrackingUrlSigner _signer;
    private readonly TrackingSimulationGrpcService _service;

    public TrackingSimulationGrpcServiceTests()
    {
        _trackingCache = Substitute.For<ITrackingMetadataCache>();
        _trackingPublisher = Substitute.For<ITrackingEventPublisher>();

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Analytics:TrackingSignatureSecret"] = "super-secret-signature-key-minimum-32-chars-long"
            })
            .Build();

        var hostEnv = Substitute.For<IHostEnvironment>();
        hostEnv.EnvironmentName.Returns("Development");
        _signer = new TrackingUrlSigner(config, hostEnv);

        _service = new TrackingSimulationGrpcService(
            _trackingCache,
            _trackingPublisher,
            _signer,
            NullLogger<TrackingSimulationGrpcService>.Instance);
    }

    [Fact]
    public async Task TrackOpen_WithValidSignature_EnqueuesOpenEventAndReturnsSuccess()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var validSignature = _signer.ComputeOpenSignature(campaignId, contactId);

        SubstituteExtensions.Returns(
            _trackingCache.GetCampaignTenantIdAsync(campaignId, Arg.Any<CancellationToken>()),
            new ValueTask<Guid>(tenantId));

        var request = new TrackOpenRequest
        {
            CampaignId = campaignId.ToString(),
            ContactId = contactId.ToString(),
            Signature = validSignature,
            Timestamp = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow),
            UserAgent = "Simulated/InboxHeroLoadTest"
        };

        // Act
        var response = await _service.TrackOpen(request, new TestServerCallContext());

        // Assert
        response.Success.Should().BeTrue();
        response.Message.Should().Be("Open event tracked");

        await _trackingPublisher.Received(1).EnqueueEventAsync(
            Arg.Is<AnalyticsEventIngested>(e =>
                e.CampaignId == campaignId &&
                e.ContactId == contactId &&
                e.TenantId == tenantId &&
                e.EventType == AnalyticsEventType.EmailOpened &&
                e.UserAgent == "Simulated/InboxHeroLoadTest"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TrackOpen_WithInvalidSignature_ReturnsFailureAndDoesNotEnqueue()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        var request = new TrackOpenRequest
        {
            CampaignId = campaignId.ToString(),
            ContactId = contactId.ToString(),
            Signature = "tampered-invalid-signature",
            Timestamp = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow),
            UserAgent = "Simulated/InboxHeroLoadTest"
        };

        // Act
        var response = await _service.TrackOpen(request, new TestServerCallContext());

        // Assert
        response.Success.Should().BeFalse();
        response.Message.Should().Be("Invalid signature");

        await _trackingPublisher.DidNotReceive().EnqueueEventAsync(
            Arg.Any<AnalyticsEventIngested>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TrackOpen_WhenCampaignNotFound_ReturnsFailureAndDoesNotEnqueue()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var validSignature = _signer.ComputeOpenSignature(campaignId, contactId);

        SubstituteExtensions.Returns(
            _trackingCache.GetCampaignTenantIdAsync(campaignId, Arg.Any<CancellationToken>()),
            new ValueTask<Guid>(Guid.Empty));

        var request = new TrackOpenRequest
        {
            CampaignId = campaignId.ToString(),
            ContactId = contactId.ToString(),
            Signature = validSignature
        };

        // Act
        var response = await _service.TrackOpen(request, new TestServerCallContext());

        // Assert
        response.Success.Should().BeFalse();
        response.Message.Should().Be("Campaign not found");

        await _trackingPublisher.DidNotReceive().EnqueueEventAsync(
            Arg.Any<AnalyticsEventIngested>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TrackClick_WithValidSignature_EnqueuesClickEventAndReturnsSuccess()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var originalUrl = "https://example.com/promo-offer";
        var validSignature = _signer.ComputeClickSignature(linkId, campaignId, contactId);

        SubstituteExtensions.Returns(
            _trackingCache.GetLinkInfoAsync(linkId, Arg.Any<CancellationToken>()),
            new ValueTask<CachedLinkInfo?>(new CachedLinkInfo(linkId, campaignId, tenantId, originalUrl)));

        var request = new TrackClickRequest
        {
            CampaignId = campaignId.ToString(),
            ContactId = contactId.ToString(),
            LinkId = linkId.ToString(),
            Signature = validSignature,
            Timestamp = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow),
            UserAgent = "Simulated/InboxHeroLoadTest"
        };

        // Act
        var response = await _service.TrackClick(request, new TestServerCallContext());

        // Assert
        response.Success.Should().BeTrue();
        response.Message.Should().Be("Click event tracked");

        await _trackingPublisher.Received(1).EnqueueEventAsync(
            Arg.Is<AnalyticsEventIngested>(e =>
                e.CampaignId == campaignId &&
                e.ContactId == contactId &&
                e.TenantId == tenantId &&
                e.LinkId == linkId &&
                e.Url == originalUrl &&
                e.EventType == AnalyticsEventType.LinkClicked &&
                e.UserAgent == "Simulated/InboxHeroLoadTest"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TrackClick_WithInvalidSignature_ReturnsFailureAndDoesNotEnqueue()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var linkId = Guid.NewGuid();

        var request = new TrackClickRequest
        {
            CampaignId = campaignId.ToString(),
            ContactId = contactId.ToString(),
            LinkId = linkId.ToString(),
            Signature = "tampered-signature"
        };

        // Act
        var response = await _service.TrackClick(request, new TestServerCallContext());

        // Assert
        response.Success.Should().BeFalse();
        response.Message.Should().Be("Invalid signature");

        await _trackingPublisher.DidNotReceive().EnqueueEventAsync(
            Arg.Any<AnalyticsEventIngested>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TrackClick_WhenLinkCampaignMismatch_ReturnsFailureAndDoesNotEnqueue()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var anotherCampaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var validSignature = _signer.ComputeClickSignature(linkId, campaignId, contactId);

        // Link exists but belongs to a different campaign
        SubstituteExtensions.Returns(
            _trackingCache.GetLinkInfoAsync(linkId, Arg.Any<CancellationToken>()),
            new ValueTask<CachedLinkInfo?>(new CachedLinkInfo(linkId, anotherCampaignId, tenantId, "https://example.com")));

        var request = new TrackClickRequest
        {
            CampaignId = campaignId.ToString(),
            ContactId = contactId.ToString(),
            LinkId = linkId.ToString(),
            Signature = validSignature
        };

        // Act
        var response = await _service.TrackClick(request, new TestServerCallContext());

        // Assert
        response.Success.Should().BeFalse();
        response.Message.Should().Be("Link not found or campaign mismatch");

        await _trackingPublisher.DidNotReceive().EnqueueEventAsync(
            Arg.Any<AnalyticsEventIngested>(),
            Arg.Any<CancellationToken>());
    }

    private sealed class TestServerCallContext : ServerCallContext
    {
        protected override string MethodCore => "Test";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override GrpcMetadata RequestHeadersCore => [];
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override GrpcMetadata ResponseTrailersCore => [];
        protected override GrpcStatus StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, []);
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotImplementedException();
        protected override Task WriteResponseHeadersAsyncCore(GrpcMetadata responseHeaders) => Task.CompletedTask;
    }
}
