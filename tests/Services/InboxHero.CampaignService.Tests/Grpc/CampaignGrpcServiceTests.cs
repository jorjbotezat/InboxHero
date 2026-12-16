namespace InboxHero.CampaignService.Tests.Grpc;

public sealed class CampaignGrpcServiceTests
{
    private static CampaignDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<CampaignDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static TestServerCallContext CreateContext(CancellationToken cancellationToken) =>
        new(cancellationToken);

    [Fact]
    public async Task ListCampaigns_StreamsDueScheduledCampaignsInPages_AndExcludesOthers()
    {
        await using var db = CreateDbContext();
        var now = DateTime.UtcNow;

        var due1 = new Campaign(Guid.NewGuid(), "Due 1", Guid.NewGuid(), Guid.NewGuid(), "A", "a@a.com", "S1");
        due1.Schedule(now.AddMinutes(5));

        var due2 = new Campaign(Guid.NewGuid(), "Due 2", Guid.NewGuid(), Guid.NewGuid(), "A", "a@a.com", "S2");
        due2.Schedule(now.AddMinutes(10));

        var due3 = new Campaign(Guid.NewGuid(), "Due 3", Guid.NewGuid(), Guid.NewGuid(), "A", "a@a.com", "S3");
        due3.Schedule(now.AddMinutes(15));

        var future = new Campaign(Guid.NewGuid(), "Future", Guid.NewGuid(), Guid.NewGuid(), "A", "a@a.com", "S4");
        future.Schedule(now.AddHours(3));

        var draft = new Campaign(Guid.NewGuid(), "Draft", Guid.NewGuid(), Guid.NewGuid(), "A", "a@a.com", "S5");

        db.Campaigns.AddRange(due1, due2, due3, future, draft);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var writtenBatches = new List<ListCampaignsBatch>();
        var responseStream = Substitute.For<IServerStreamWriter<ListCampaignsBatch>>();
        responseStream.WriteAsync(Arg.Do<ListCampaignsBatch>(b => writtenBatches.Add(b)), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var service = new CampaignGrpcService(db, NullLogger<CampaignGrpcService>.Instance);
        var request = new ListCampaignsRequest
        {
            ScheduledBefore = Timestamp.FromDateTime(DateTime.SpecifyKind(now.AddHours(1), DateTimeKind.Utc)),
            PageSize = 2
        };

        await service.ListCampaigns(request, responseStream, CreateContext(TestContext.Current.CancellationToken));

        writtenBatches.Should().HaveCount(2);
        writtenBatches[0].Campaigns.Should().HaveCount(2);
        writtenBatches[1].Campaigns.Should().HaveCount(1);

        var streamedIds = writtenBatches.SelectMany(b => b.Campaigns).Select(c => Guid.Parse(c.CampaignId)).ToList();
        streamedIds.Should().BeEquivalentTo([due1.Id, due2.Id, due3.Id]);
    }

    [Fact]
    public async Task ListCampaigns_NoMatchingCampaigns_WritesNothing()
    {
        await using var db = CreateDbContext();
        var responseStream = Substitute.For<IServerStreamWriter<ListCampaignsBatch>>();
        var service = new CampaignGrpcService(db, NullLogger<CampaignGrpcService>.Instance);

        await service.ListCampaigns(
            new ListCampaignsRequest { PageSize = 0 },
            responseStream,
            CreateContext(TestContext.Current.CancellationToken));

        await responseStream.DidNotReceive().WriteAsync(Arg.Any<ListCampaignsBatch>(), Arg.Any<CancellationToken>());
    }

    private sealed class TestServerCallContext(CancellationToken cancellationToken) : ServerCallContext
    {
        protected override string MethodCore => "ListCampaigns";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.UtcNow.AddMinutes(5);
        protected override Metadata RequestHeadersCore => [];
        protected override CancellationToken CancellationTokenCore => cancellationToken;
        protected override Metadata ResponseTrailersCore => [];
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(string.Empty, new Dictionary<string, List<AuthProperty>>());
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) =>
            throw new NotSupportedException();
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }
}
