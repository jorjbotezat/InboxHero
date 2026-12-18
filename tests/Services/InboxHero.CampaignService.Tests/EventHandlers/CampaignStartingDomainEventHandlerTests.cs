namespace InboxHero.CampaignService.Tests.EventHandlers;

public sealed class CampaignStartingDomainEventHandlerTests
{
    [Fact]
    public async Task Handle_WhenCampaignNotFound_ReturnsWithoutCallingDependencies()
    {
        await using var dbContext = CreateDbContext();
        var (handler, listContacts, _, _, _) = CreateHandler(dbContext);

        await handler.Handle(
            new CampaignStartingDomainEvent { CampaignId = Guid.NewGuid(), TenantId = Guid.NewGuid() },
            TestContext.Current.CancellationToken);

        listContacts.DidNotReceiveWithAnyArgs()
            .StreamSegmentContacts(default!, default, default, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(CampaignStatus.Running)]
    [InlineData(CampaignStatus.Completed)]
    [InlineData(CampaignStatus.Cancelled)]
    [InlineData(CampaignStatus.Failed)]
    public async Task Handle_WhenCampaignNotScheduledOrStarting_IgnoresWithoutChangingStatus(CampaignStatus initialStatus)
    {
        await using var dbContext = CreateDbContext();
        var campaign = CreateCampaignInStatus(initialStatus);
        dbContext.Campaigns.Add(campaign);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var (handler, listContacts, _, _, _) = CreateHandler(dbContext);

        await handler.Handle(
            new CampaignStartingDomainEvent { CampaignId = campaign.Id, TenantId = campaign.TenantId },
            TestContext.Current.CancellationToken);

        var reloaded = await dbContext.Campaigns.FirstAsync(
            c => c.Id == campaign.Id, TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(initialStatus);
        listContacts.DidNotReceiveWithAnyArgs()
            .StreamSegmentContacts(default!, default, default, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(CampaignStatus.Scheduled)]
    [InlineData(CampaignStatus.Starting)]
    public async Task Handle_WhenScheduledOrStarting_CachesDataAndTransitionsToRunning(CampaignStatus initialStatus)
    {
        await using var dbContext = CreateDbContext();
        var campaign = CreateCampaignInStatus(initialStatus);
        dbContext.Campaigns.Add(campaign);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var (handler, listContacts, getSegment, getTemplate, _) = CreateHandler(dbContext);
        ConfigureSuccessfulGrpcCalls(listContacts, getSegment, getTemplate, campaign);

        await handler.Handle(
            new CampaignStartingDomainEvent { CampaignId = campaign.Id, TenantId = campaign.TenantId },
            TestContext.Current.CancellationToken);

        var reloaded = await dbContext.Campaigns.FirstAsync(
            c => c.Id == campaign.Id, TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(CampaignStatus.Running);
    }

    [Theory]
    [InlineData(StatusCode.Unavailable)]
    [InlineData(StatusCode.DeadlineExceeded)]
    [InlineData(StatusCode.ResourceExhausted)]
    [InlineData(StatusCode.Aborted)]
    public async Task Handle_WhenTransientGrpcErrorOccurs_RethrowsWithoutMarkingFailed(StatusCode statusCode)
    {
        await using var dbContext = CreateDbContext();
        var campaign = CreateCampaignInStatus(CampaignStatus.Starting);
        dbContext.Campaigns.Add(campaign);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var (handler, listContacts, _, _, _) = CreateHandler(dbContext);
        listContacts.StreamSegmentContacts(
                Arg.Any<StreamSegmentContactsRequest>(),
                Arg.Any<Metadata>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => throw new RpcException(new Status(statusCode, "transient error")));

        var act = () => handler.Handle(
            new CampaignStartingDomainEvent { CampaignId = campaign.Id, TenantId = campaign.TenantId },
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<RpcException>();

        var reloaded = await dbContext.Campaigns.FirstAsync(
            c => c.Id == campaign.Id, TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(CampaignStatus.Starting);
    }

    [Fact]
    public async Task Handle_WhenTimeoutExceptionOccurs_RethrowsWithoutMarkingFailed()
    {
        await using var dbContext = CreateDbContext();
        var campaign = CreateCampaignInStatus(CampaignStatus.Starting);
        dbContext.Campaigns.Add(campaign);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var (handler, listContacts, _, _, _) = CreateHandler(dbContext);
        listContacts.StreamSegmentContacts(
                Arg.Any<StreamSegmentContactsRequest>(),
                Arg.Any<Metadata>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => throw new TimeoutException("timed out"));

        var act = () => handler.Handle(
            new CampaignStartingDomainEvent { CampaignId = campaign.Id, TenantId = campaign.TenantId },
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<TimeoutException>();

        var reloaded = await dbContext.Campaigns.FirstAsync(
            c => c.Id == campaign.Id, TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(CampaignStatus.Starting);
    }

    [Theory]
    [InlineData(StatusCode.NotFound)]
    [InlineData(StatusCode.InvalidArgument)]
    public async Task Handle_WhenPermanentGrpcErrorOccurs_MarksCampaignFailedAndDoesNotRethrow(StatusCode statusCode)
    {
        await using var dbContext = CreateDbContext();
        var campaign = CreateCampaignInStatus(CampaignStatus.Starting);
        dbContext.Campaigns.Add(campaign);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var (handler, listContacts, _, _, _) = CreateHandler(dbContext);
        listContacts.StreamSegmentContacts(
                Arg.Any<StreamSegmentContactsRequest>(),
                Arg.Any<Metadata>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => throw new RpcException(new Status(statusCode, "not found")));

        await handler.Handle(
            new CampaignStartingDomainEvent { CampaignId = campaign.Id, TenantId = campaign.TenantId },
            TestContext.Current.CancellationToken);

        var reloaded = await dbContext.Campaigns.FirstAsync(
            c => c.Id == campaign.Id, TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(CampaignStatus.Failed);
    }

    [Fact]
    public async Task Handle_WhenCanceled_RethrowsOperationCanceledException_WithoutMarkingFailed()
    {
        await using var dbContext = CreateDbContext();
        var campaign = CreateCampaignInStatus(CampaignStatus.Starting);
        dbContext.Campaigns.Add(campaign);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        using var cts = new CancellationTokenSource();
        var (handler, listContacts, _, _, _) = CreateHandler(dbContext);
        listContacts.StreamSegmentContacts(
                Arg.Any<StreamSegmentContactsRequest>(),
                Arg.Any<Metadata>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            });

        var act = () => handler.Handle(
            new CampaignStartingDomainEvent { CampaignId = campaign.Id, TenantId = campaign.TenantId },
            cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();

        var reloaded = await dbContext.Campaigns.FirstAsync(
            c => c.Id == campaign.Id, TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(CampaignStatus.Starting);
    }

    private static (
        CampaignStartingDomainEventHandler Handler,
        ListSegmentContactsService.ListSegmentContactsServiceClient ListContacts,
        GetSegmentService.GetSegmentServiceClient GetSegment,
        GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient GetTemplate,
        IDatabase RedisDb) CreateHandler(CampaignDbContext dbContext)
    {
        var listContacts = Substitute.For<ListSegmentContactsService.ListSegmentContactsServiceClient>();
        var getSegment = Substitute.For<GetSegmentService.GetSegmentServiceClient>();
        var getTemplate = Substitute.For<GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient>();
        var redisConnection = Substitute.For<IConnectionMultiplexer>();
        var redisDb = Substitute.For<IDatabase>();
        redisConnection.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(redisDb);

        var handler = new CampaignStartingDomainEventHandler(
            NullLogger<CampaignStartingDomainEventHandler>.Instance,
            dbContext,
            listContacts,
            getSegment,
            getTemplate,
            redisConnection);

        return (handler, listContacts, getSegment, getTemplate, redisDb);
    }

    private static void ConfigureSuccessfulGrpcCalls(
        ListSegmentContactsService.ListSegmentContactsServiceClient listContacts,
        GetSegmentService.GetSegmentServiceClient getSegment,
        GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient getTemplate,
        Campaign campaign)
    {
        var contactStream = new FakeAsyncStreamReader<ContactContent>([
            new ContactContent { Id = Guid.NewGuid().ToString(), TenantId = campaign.TenantId.ToString(), ContentJson = "{\"email\":\"a@b.com\"}" }
        ]);
        var streamingCall = new AsyncServerStreamingCall<ContactContent>(
            contactStream,
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => [],
            () => { });

        listContacts.StreamSegmentContacts(
                Arg.Any<StreamSegmentContactsRequest>(),
                Arg.Any<Metadata>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(streamingCall);

        var templateCall = new AsyncUnaryCall<GetHtmlEmailTemplateResponse>(
            Task.FromResult(new GetHtmlEmailTemplateResponse { HtmlContent = "<p>Hello</p>" }),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => [],
            () => { });

        getTemplate.GetHtmlEmailTemplateAsync(
                Arg.Any<GetHtmlEmailTemplateRequest>(),
                Arg.Any<Metadata>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(templateCall);

        var segmentCall = new AsyncUnaryCall<GetSegmentResponse>(
            Task.FromResult(new GetSegmentResponse
            {
                SegmentId = campaign.SegmentId.ToString(),
                TenantId = campaign.TenantId.ToString(),
                Name = "All",
                CriteriaJson = "{}"
            }),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => [],
            () => { });

        getSegment.GetSegmentAsync(
                Arg.Any<GetSegmentRequest>(),
                Arg.Any<Metadata>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(segmentCall);
    }

    private static CampaignDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<CampaignDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new CampaignDbContext(options);
    }

    private static Campaign CreateCampaignInStatus(CampaignStatus status)
    {
        var campaign = new Campaign(
            Guid.NewGuid(),
            "Launch",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Team",
            "team@inboxhero.io",
            "Hello");

        switch (status)
        {
            case CampaignStatus.Scheduled:
                campaign.Schedule(DateTime.UtcNow.AddHours(1));
                break;
            case CampaignStatus.Starting:
                campaign.Schedule(DateTime.UtcNow.AddHours(1));
                campaign.Starting();
                break;
            case CampaignStatus.Running:
                campaign.Schedule(DateTime.UtcNow.AddHours(1));
                campaign.Starting();
                campaign.Start();
                break;
            case CampaignStatus.Completed:
                campaign.Schedule(DateTime.UtcNow.AddHours(1));
                campaign.Starting();
                campaign.Start();
                campaign.Complete();
                break;
            case CampaignStatus.Cancelled:
                campaign.Cancel();
                break;
            case CampaignStatus.Failed:
                campaign.Failed();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status), status, null);
        }

        return campaign;
    }

    private sealed class FakeAsyncStreamReader<T>(IEnumerable<T> items) : IAsyncStreamReader<T>
    {
        private readonly IEnumerator<T> _enumerator = items.GetEnumerator();

        public T Current => _enumerator.Current;

        public Task<bool> MoveNext(CancellationToken cancellationToken) =>
            Task.FromResult(_enumerator.MoveNext());
    }
}
