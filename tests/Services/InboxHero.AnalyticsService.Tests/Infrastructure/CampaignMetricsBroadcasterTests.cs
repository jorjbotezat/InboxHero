namespace InboxHero.AnalyticsService.Tests.Infrastructure;

public sealed class CampaignMetricsBroadcasterTests
{
    private static (IServiceScopeFactory ScopeFactory, AnalyticsDbContext Db) CreateScopeFactory()
    {
        var services = new ServiceCollection();
        var dbName = Guid.NewGuid().ToString();

        services.AddDbContext<AnalyticsDbContext>(options =>
            options.UseInMemoryDatabase(dbName));

        var sp = services.BuildServiceProvider();
        var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();
        var db = sp.GetRequiredService<AnalyticsDbContext>();

        return (scopeFactory, db);
    }

    [Fact]
    public async Task GetSnapshotAsync_ShouldReturnLiveAggregates_AndCampaignLinks()
    {
        var (scopeFactory, db) = CreateScopeFactory();
        var broadcaster = new CampaignMetricsBroadcaster(scopeFactory, NullLogger<CampaignMetricsBroadcaster>.Instance);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contact1 = Guid.NewGuid();
        var contact2 = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var link = new CampaignLink(Guid.NewGuid(), tenantId, campaignId, "https://inboxhero.io", 0);

        db.CampaignLinks.Add(link);
        db.AnalyticsEvents.AddRange(
            new AnalyticsEvent
            {
                Id = "e-1",
                EventType = AnalyticsEventType.EmailSent,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now
            },
            new AnalyticsEvent
            {
                Id = "e-2",
                EventType = AnalyticsEventType.EmailFailed,
                CampaignId = campaignId,
                ContactId = contact2,
                TenantId = tenantId,
                Timestamp = now
            },
            new AnalyticsEvent
            {
                Id = "e-3",
                EventType = AnalyticsEventType.EmailOpened,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now.AddMinutes(1)
            },
            new AnalyticsEvent
            {
                Id = "e-4",
                EventType = AnalyticsEventType.LinkClicked,
                CampaignId = campaignId,
                ContactId = contact1,
                TenantId = tenantId,
                Timestamp = now.AddMinutes(2),
                LinkId = link.Id,
                Url = link.OriginalUrl
            });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var snapshot = await broadcaster.GetSnapshotAsync(tenantId, campaignId, CancellationToken.None);

        snapshot.Should().NotBeNull();
        snapshot.CampaignId.Should().Be(campaignId);
        snapshot.TenantId.Should().Be(tenantId);
        snapshot.EmailsSent.Should().Be(1);
        snapshot.EmailsFailed.Should().Be(1);
        snapshot.EmailsOpened.Should().Be(1);
        snapshot.UniqueOpens.Should().Be(1);
        snapshot.TotalClicks.Should().Be(1);
        snapshot.UniqueClicks.Should().Be(1);
        snapshot.IsCompleted.Should().BeFalse();
        snapshot.Links.Should().ContainSingle();
        snapshot.Links[0].TotalClicks.Should().Be(1);
        snapshot.Links[0].UniqueClicks.Should().Be(1);
    }

    [Fact]
    public async Task SubscribeCampaignAsync_ShouldReceivePushedMetrics_WhenFlushed()
    {
        var (scopeFactory, db) = CreateScopeFactory();
        var broadcaster = new CampaignMetricsBroadcaster(scopeFactory, NullLogger<CampaignMetricsBroadcaster>.Instance);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        db.AnalyticsEvents.Add(new AnalyticsEvent
        {
            Id = "live-1",
            EventType = AnalyticsEventType.EmailSent,
            CampaignId = campaignId,
            ContactId = contactId,
            TenantId = tenantId,
            Timestamp = now
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var enumerator = broadcaster.SubscribeCampaignAsync(tenantId, campaignId, cts.Token).GetAsyncEnumerator(cts.Token);

        // Mark dirty
        broadcaster.MarkDirty(tenantId, campaignId, isCompleted: true);

        // Trigger background execution or reflection flush
        var method = typeof(CampaignMetricsBroadcaster).GetMethod("FlushDirtyCampaignsAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var flushTask = (Task)method!.Invoke(broadcaster, [cts.Token])!;
        await flushTask;

        var hasItem = await enumerator.MoveNextAsync();
        hasItem.Should().BeTrue();
        var received = enumerator.Current;
        received.CampaignId.Should().Be(campaignId);
        received.EmailsSent.Should().Be(1);
        received.IsCompleted.Should().BeTrue();

        await enumerator.DisposeAsync();
    }

    [Fact]
    public async Task SubscribeTenantAsync_ShouldReceivePushedMetrics_ForAnyCampaignInTenant()
    {
        var (scopeFactory, db) = CreateScopeFactory();
        var broadcaster = new CampaignMetricsBroadcaster(scopeFactory, NullLogger<CampaignMetricsBroadcaster>.Instance);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        db.AnalyticsEvents.Add(new AnalyticsEvent
        {
            Id = "tenant-1",
            EventType = AnalyticsEventType.EmailSent,
            CampaignId = campaignId,
            ContactId = contactId,
            TenantId = tenantId,
            Timestamp = now
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var enumerator = broadcaster.SubscribeTenantAsync(tenantId, cts.Token).GetAsyncEnumerator(cts.Token);

        broadcaster.MarkDirty(tenantId, campaignId, isCompleted: false);

        var method = typeof(CampaignMetricsBroadcaster).GetMethod("FlushDirtyCampaignsAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var flushTask = (Task)method!.Invoke(broadcaster, [cts.Token])!;
        await flushTask;

        var hasItem = await enumerator.MoveNextAsync();
        hasItem.Should().BeTrue();
        var received = enumerator.Current;
        received.CampaignId.Should().Be(campaignId);
        received.EmailsSent.Should().Be(1);

        await enumerator.DisposeAsync();
    }

    [Fact]
    public async Task BatchAnalyticsEventsConsumer_ShouldMarkCampaignDirty_WhenEventsOrCompletedProcessed()
    {
        var (scopeFactory, _) = CreateScopeFactory();
        var mockBroadcaster = Substitute.For<ICampaignMetricsBroadcaster>();
        var mockQueue = Substitute.For<ICampaignExecutiveSummaryQueue>();
        var mockConsumer = Substitute.For<IConsumer<string, string>>();

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        var consumer = new BatchAnalyticsEventsConsumer(
            "localhost:9092",
            "test-group",
            "email-events",
            scopeFactory,
            NullLogger<BatchAnalyticsEventsConsumer>.Instance,
            broadcaster: mockBroadcaster,
            summaryQueue: mockQueue);

        var completedPayload = System.Text.Json.JsonSerializer.Serialize(new CampaignEmailsCompletedEvent(
            campaignId,
            tenantId,
            10,
            9,
            1,
            DateTime.UtcNow));

        var completedEnvelope = System.Text.Json.JsonSerializer.Serialize(new OutboxEnvelope
        {
            Id = Guid.NewGuid().ToString(),
            Type = nameof(CampaignEmailsCompletedEvent),
            Payload = completedPayload,
            TenantId = tenantId,
            OccurredOn = DateTime.UtcNow
        });

        var batch = new List<ConsumeResult<string, string>>
        {
            new()
            {
                Topic = "email-events",
                Partition = new Partition(0),
                Offset = new Offset(1),
                Message = new Message<string, string>
                {
                    Key = campaignId.ToString(),
                    Value = completedEnvelope
                }
            }
        };

        await consumer.ProcessBatchAsync(mockConsumer, batch, CancellationToken.None);

        mockBroadcaster.Received(1).MarkDirty(tenantId, campaignId, true);
        mockQueue.Received(1).TryEnqueue(tenantId, campaignId);
    }

    [Fact]
    public async Task GetSnapshotAsync_ShouldIncludePersistedExecutiveSummary_WhenPresent()
    {
        var (scopeFactory, db) = CreateScopeFactory();
        var broadcaster = new CampaignMetricsBroadcaster(scopeFactory, NullLogger<CampaignMetricsBroadcaster>.Instance);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        var summary = CampaignExecutiveSummary.Create(tenantId, campaignId);
        summary.MarkCompleted(
            ExecutiveVerdict.Strong,
            "Great campaign",
            "Delivered cleanly.",
            "[]", "[]", "[]", "{}",
            "gemini-2.5-flash",
            DateTimeOffset.UtcNow);
        db.CampaignExecutiveSummaries.Add(summary);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var snapshot = await broadcaster.GetSnapshotAsync(tenantId, campaignId, CancellationToken.None);

        snapshot.Should().NotBeNull();
        snapshot.IsCompleted.Should().BeTrue();
        snapshot.ExecutiveSummary.Should().NotBeNull();
        snapshot.ExecutiveSummary.Status.Should().Be(ExecutiveSummaryStatus.Completed);
        snapshot.ExecutiveSummary.Headline.Should().Be("Great campaign");
    }

    [Fact]
    public void CampaignExecutiveSummaryQueue_DeduplicatesUntilCompleted()
    {
        var queue = new CampaignExecutiveSummaryQueue();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        queue.TryEnqueue(tenantId, campaignId).Should().BeTrue();
        queue.TryEnqueue(tenantId, campaignId).Should().BeFalse();

        queue.MarkCompleted(tenantId, campaignId);
        queue.TryEnqueue(tenantId, campaignId).Should().BeTrue();
    }

    [Fact]
    public async Task FlushDirtyCampaignsAsync_WithRedisAndZeroLocalSubscribers_PublishesToRemoteReplica()
    {
        var (scopeFactory1, db1) = CreateScopeFactory();
        var (scopeFactory2, _) = CreateScopeFactory();
        var handlers = new System.Collections.Concurrent.ConcurrentDictionary<string, Action<RedisChannel, RedisValue>>(StringComparer.Ordinal);
        var connection = CreateInMemoryPubSubConnection(handlers);

        using var producerReplica = new CampaignMetricsBroadcaster(
            scopeFactory1,
            NullLogger<CampaignMetricsBroadcaster>.Instance,
            connection);
        using var subscriberReplica = new CampaignMetricsBroadcaster(
            scopeFactory2,
            NullLogger<CampaignMetricsBroadcaster>.Instance,
            connection);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        db1.AnalyticsEvents.Add(new AnalyticsEvent
        {
            Id = "remote-1",
            EventType = AnalyticsEventType.EmailSent,
            CampaignId = campaignId,
            ContactId = Guid.NewGuid(),
            TenantId = tenantId,
            Timestamp = DateTimeOffset.UtcNow
        });
        await db1.SaveChangesAsync(TestContext.Current.CancellationToken);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var campaignEnum = subscriberReplica.SubscribeCampaignAsync(tenantId, campaignId, cts.Token).GetAsyncEnumerator(cts.Token);
        await using var tenantEnum = subscriberReplica.SubscribeTenantAsync(tenantId, cts.Token).GetAsyncEnumerator(cts.Token);

        // Producer replica has 0 local subscribers, yet still queries DB and publishes via Redis backplane
        producerReplica.MarkDirty(tenantId, campaignId, isCompleted: true);

        var method = typeof(CampaignMetricsBroadcaster).GetMethod(
            "FlushDirtyCampaignsAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        await (Task)method!.Invoke(producerReplica, [cts.Token])!;

        (await campaignEnum.MoveNextAsync()).Should().BeTrue();
        campaignEnum.Current.CampaignId.Should().Be(campaignId);
        campaignEnum.Current.EmailsSent.Should().Be(1);
        campaignEnum.Current.IsCompleted.Should().BeTrue();

        (await tenantEnum.MoveNextAsync()).Should().BeTrue();
        tenantEnum.Current.CampaignId.Should().Be(campaignId);
        tenantEnum.Current.EmailsSent.Should().Be(1);

        await cts.CancelAsync();
        await campaignEnum.DisposeAsync();
        await tenantEnum.DisposeAsync();
        handlers.Should().BeEmpty();
    }

    private static IConnectionMultiplexer CreateInMemoryPubSubConnection(
        System.Collections.Concurrent.ConcurrentDictionary<string, Action<RedisChannel, RedisValue>> handlers)
    {
        var subscriber = Substitute.For<ISubscriber>();
        subscriber
            .When(s => s.Subscribe(Arg.Any<RedisChannel>(), Arg.Any<Action<RedisChannel, RedisValue>>(), Arg.Any<CommandFlags>()))
            .Do(c => handlers[c.ArgAt<RedisChannel>(0).ToString()] = c.ArgAt<Action<RedisChannel, RedisValue>>(1));
        subscriber
            .When(s => s.Unsubscribe(Arg.Any<RedisChannel>(), Arg.Any<Action<RedisChannel, RedisValue>>(), Arg.Any<CommandFlags>()))
            .Do(c => handlers.TryRemove(c.ArgAt<RedisChannel>(0).ToString(), out _));
        subscriber
            .Publish(Arg.Any<RedisChannel>(), Arg.Any<RedisValue>(), Arg.Any<CommandFlags>())
            .Returns(c =>
            {
                var ch = c.ArgAt<RedisChannel>(0);
                if (!handlers.TryGetValue(ch.ToString(), out var h))
                {
                    return 0L;
                }

                h(ch, c.ArgAt<RedisValue>(1));
                return 1L;
            });

        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetSubscriber(Arg.Any<object?>()).Returns(subscriber);
        return redis;
    }
}
