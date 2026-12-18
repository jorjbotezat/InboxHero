namespace InboxHero.AnalyticsService.Tests.Grpc;

public sealed class EngagementGrpcServiceTests
{
    private static AnalyticsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AnalyticsDbContext(options);
    }

    [Fact]
    public async Task StreamEngagement_StreamsSentFailedOpenedAndClickedEventsOrderedByTimestamp()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contact1 = Guid.NewGuid();
        var contact2 = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var t0 = DateTimeOffset.UtcNow.AddMinutes(-10);

        db.AnalyticsEvents.AddRange(
            CreateEvent("e4", tenantId, campaignId, contact1, AnalyticsEventType.LinkClicked, t0.AddMinutes(3), linkId, "https://acme.com/pricing"),
            CreateEvent("e1", tenantId, campaignId, contact1, AnalyticsEventType.EmailSent, t0),
            CreateEvent("e3", tenantId, campaignId, contact1, AnalyticsEventType.EmailOpened, t0.AddMinutes(2)),
            CreateEvent("e2", tenantId, campaignId, contact2, AnalyticsEventType.EmailFailed, t0.AddMinutes(1)));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = new EngagementGrpcService(db);
        var streamWriter = new CollectingServerStreamWriter<EngagementEventResponse>();

        await service.StreamEngagement(
            new StreamEngagementRequest { CampaignId = campaignId.ToString("N") },
            streamWriter,
            new TestServerCallContext(TestContext.Current.CancellationToken));

        streamWriter.Items.Should().HaveCount(4);
        streamWriter.Items.Select(i => i.EventType).Should().Equal(
            nameof(AnalyticsEventType.EmailSent),
            nameof(AnalyticsEventType.EmailFailed),
            nameof(AnalyticsEventType.EmailOpened),
            nameof(AnalyticsEventType.LinkClicked));

        var clickEvent = streamWriter.Items[3];
        new Guid(clickEvent.TenantId.Span).Should().Be(tenantId);
        new Guid(clickEvent.CampaignId.Span).Should().Be(campaignId);
        new Guid(clickEvent.ContactId.Span).Should().Be(contact1);
        new Guid(clickEvent.LinkId.Span).Should().Be(linkId);
        clickEvent.Url.Should().Be("https://acme.com/pricing");
    }

    [Fact]
    public async Task StreamEngagement_FiltersByTenantIdAndCampaignId()
    {
        await using var db = CreateDbContext();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var campaignA = Guid.NewGuid();
        var campaignB = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        db.AnalyticsEvents.AddRange(
            CreateEvent("a1", tenantA, campaignA, contactId, AnalyticsEventType.EmailSent, now),
            CreateEvent("a2", tenantA, campaignB, contactId, AnalyticsEventType.EmailOpened, now.AddSeconds(1)),
            CreateEvent("b1", tenantB, campaignA, contactId, AnalyticsEventType.EmailFailed, now.AddSeconds(2)));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = new EngagementGrpcService(db);
        var streamWriter = new CollectingServerStreamWriter<EngagementEventResponse>();

        await service.StreamEngagement(
            new StreamEngagementRequest
            {
                TenantId = Google.Protobuf.ByteString.CopyFrom(tenantA.ToByteArray()),
                CampaignId = campaignA.ToString()
            },
            streamWriter,
            new TestServerCallContext(TestContext.Current.CancellationToken));

        streamWriter.Items.Should().ContainSingle();
        streamWriter.Items[0].EventType.Should().Be(nameof(AnalyticsEventType.EmailSent));
        new Guid(streamWriter.Items[0].TenantId.Span).Should().Be(tenantA);
        new Guid(streamWriter.Items[0].CampaignId.Span).Should().Be(campaignA);
    }

    private static AnalyticsEvent CreateEvent(
        string id,
        Guid tenantId,
        Guid campaignId,
        Guid contactId,
        AnalyticsEventType eventType,
        DateTimeOffset timestamp,
        Guid? linkId = null,
        string? url = null) =>
        new()
        {
            Id = id,
            TenantId = tenantId,
            CampaignId = campaignId,
            ContactId = contactId,
            EventType = eventType,
            Timestamp = timestamp,
            LinkId = linkId,
            Url = url
        };

    private sealed class CollectingServerStreamWriter<T> : IServerStreamWriter<T>
    {
        public List<T> Items { get; } = [];
        public WriteOptions? WriteOptions { get; set; }

        public Task WriteAsync(T message)
        {
            Items.Add(message);
            return Task.CompletedTask;
        }

        public Task WriteAsync(T message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return WriteAsync(message);
        }
    }

    private sealed class TestServerCallContext(CancellationToken cancellationToken) : ServerCallContext
    {
        protected override string MethodCore => "StreamEngagement";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override GrpcMetadata RequestHeadersCore => [];
        protected override CancellationToken CancellationTokenCore => cancellationToken;
        protected override GrpcMetadata ResponseTrailersCore => [];
        protected override GrpcStatus StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, []);
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotImplementedException();
        protected override Task WriteResponseHeadersAsyncCore(GrpcMetadata responseHeaders) => Task.CompletedTask;
    }
}
