namespace InboxHero.Shared.Tests.Realtime;

public sealed class RedisChannelBackplaneTests
{
    [Fact]
    public async Task EnsureSubscribed_RefCountsMultipleSubscribersPerKey_AndUnsubscribesOnlyWhenLastLeaves()
    {
        var (redis, subscriber) = CreateMockRedis();
        using var backplane = new RedisChannelBackplane<string, TestRealtimeEvent>(
            redis,
            "inboxhero:test",
            static key => key,
            TestRealtimeJsonContext.Default.TestRealtimeEvent,
            NullLogger.Instance);
        using var hub = new ChannelSubscriberHub<string, TestRealtimeEvent>(backplane: backplane, logger: NullLogger.Instance);

        using var cts1 = new CancellationTokenSource();
        using var cts2 = new CancellationTokenSource();
        var e1 = hub.SubscribeAsync("room-1", cts1.Token).GetAsyncEnumerator(cts1.Token);
        var e2 = hub.SubscribeAsync("room-1", cts2.Token).GetAsyncEnumerator(cts2.Token);
        var move1 = e1.MoveNextAsync().AsTask();
        var move2 = e2.MoveNextAsync().AsTask();

        AssertSubscribed(subscriber, "inboxhero:test:room-1", 1);

        await cts1.CancelAsync();
        await move1;
        await e1.DisposeAsync();

        AssertNotUnsubscribed(subscriber);

        await cts2.CancelAsync();
        await move2;
        await e2.DisposeAsync();

        AssertUnsubscribed(subscriber, "inboxhero:test:room-1", 1);

        using var cts3 = new CancellationTokenSource();
        await using var e3 = hub.SubscribeAsync("room-1", cts3.Token).GetAsyncEnumerator(cts3.Token);
        var move3 = e3.MoveNextAsync().AsTask();
        AssertSubscribed(subscriber, "inboxhero:test:room-1", 2);
        await cts3.CancelAsync();
        await move3;
    }

    [Fact]
    public async Task Publish_WithBackplane_PublishesOnlyToRedis_AndLoopbackDeliversOnce()
    {
        var bus = new FakeRedisServer();
        using var hub = CreateHub(bus, "inboxhero:test");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var received = new List<TestRealtimeEvent>();
        var stream = hub.SubscribeAsync("alpha", cts.Token);
        var readTask = Task.Run(async () =>
        {
            await foreach (var item in stream.WithCancellation(cts.Token))
            {
                received.Add(item);
                if (received.Count == 1)
                {
                    await cts.CancelAsync();
                }
            }
        }, TestContext.Current.CancellationToken);

        // Publish with 0 local subscribers on "beta" still publishes to Redis
        hub.Publish("beta", new TestRealtimeEvent("beta", 0));
        bus.PublishCount.Should().Be(1);

        hub.Publish("alpha", new TestRealtimeEvent("alpha", 1));
        await readTask;

        bus.PublishCount.Should().Be(2);
        received.Should().ContainSingle()
            .Which.Should().Be(new TestRealtimeEvent("alpha", 1));
    }

    [Fact]
    public async Task Publish_CrossReplicaFanOut_DeliversToRemoteSubscriber()
    {
        var bus = new FakeRedisServer();
        using var replica1 = CreateHub(bus, "inboxhero:test");
        using var replica2 = CreateHub(bus, "inboxhero:test");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await using var enumerator = replica2.SubscribeAsync("campaign-7", cts.Token).GetAsyncEnumerator(cts.Token);

        replica1.Publish("campaign-7", new TestRealtimeEvent("updated", 42));

        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(new TestRealtimeEvent("updated", 42));
        await cts.CancelAsync();
    }

    [Fact]
    public async Task Publish_WhenRedisThrows_FallsBackToLocalSubscribers()
    {
        var (redis, subscriber) = CreateMockRedis();
        StubPublishThrows(subscriber, "Simulated Redis outage");

        using var backplane = new RedisChannelBackplane<string, TestRealtimeEvent>(
            redis,
            "inboxhero:test",
            static key => key,
            TestRealtimeJsonContext.Default.TestRealtimeEvent,
            NullLogger.Instance);
        using var hub = new ChannelSubscriberHub<string, TestRealtimeEvent>(backplane: backplane, logger: NullLogger.Instance);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await using var enumerator = hub.SubscribeAsync("k1", cts.Token).GetAsyncEnumerator(cts.Token);

        hub.Publish("k1", new TestRealtimeEvent("local-fallback", 9));

        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(new TestRealtimeEvent("local-fallback", 9));
        await cts.CancelAsync();
    }

    [Fact]
    public async Task SubscribeAndUnsubscribe_WhenRedisThrows_DoNotThrowAndLocalHubContinues()
    {
        var (redis, subscriber) = CreateMockRedis();
        subscriber
            .When(s => s.Subscribe(Arg.Any<RedisChannel>(), Arg.Any<Action<RedisChannel, RedisValue>>(), Arg.Any<CommandFlags>()))
            .Do(_ => throw new RedisException("Subscribe failed"));
        subscriber
            .When(s => s.Unsubscribe(Arg.Any<RedisChannel>(), Arg.Any<Action<RedisChannel, RedisValue>>(), Arg.Any<CommandFlags>()))
            .Do(_ => throw new RedisException("Unsubscribe failed"));

        using var backplane = new RedisChannelBackplane<string, TestRealtimeEvent>(
            redis,
            "inboxhero:test",
            static key => key,
            TestRealtimeJsonContext.Default.TestRealtimeEvent,
            NullLogger.Instance);
        using var hub = new ChannelSubscriberHub<string, TestRealtimeEvent>(backplane: backplane, logger: NullLogger.Instance);

        using var cts = new CancellationTokenSource();
        var enumerator = hub.SubscribeAsync("k-err", cts.Token).GetAsyncEnumerator(cts.Token);
        await cts.CancelAsync();
        await enumerator.DisposeAsync();

        // Also verify Unsubscribe throws after a successful Subscribe does not propagate.
        var (redis2, subscriber2) = CreateMockRedis();
        subscriber2
            .When(s => s.Unsubscribe(Arg.Any<RedisChannel>(), Arg.Any<Action<RedisChannel, RedisValue>>(), Arg.Any<CommandFlags>()))
            .Do(_ => throw new RedisException("Unsubscribe failed"));

        using var backplane2 = new RedisChannelBackplane<string, TestRealtimeEvent>(
            redis2,
            "inboxhero:test",
            static key => key,
            TestRealtimeJsonContext.Default.TestRealtimeEvent,
            NullLogger.Instance);
        backplane2.EnsureSubscribed("k-ok", static _ => { });
        var act = () => backplane2.Unsubscribe("k-ok");
        act.Should().NotThrow();
    }

    [Fact]
    public async Task IncomingMessage_WhenJsonIsInvalidOrEmpty_IsIgnoredWithoutCrashing()
    {
        var bus = new FakeRedisServer();
        using var hub = CreateHub(bus, "inboxhero:test");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await using var enumerator = hub.SubscribeAsync("k-json", cts.Token).GetAsyncEnumerator(cts.Token);

        bus.BroadcastRaw(RedisChannel.Literal("inboxhero:test:k-json"), RedisValue.EmptyString);
        bus.BroadcastRaw(RedisChannel.Literal("inboxhero:test:k-json"), "{not-valid-json"u8.ToArray());
        hub.Publish("k-json", new TestRealtimeEvent("valid", 3));

        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(new TestRealtimeEvent("valid", 3));
        await cts.CancelAsync();
    }

    [Fact]
    public void Dispose_UnsubscribesAllActiveChannels_AndIsIdempotent()
    {
        var (redis, subscriber) = CreateMockRedis();
        var backplane = new RedisChannelBackplane<string, TestRealtimeEvent>(
            redis,
            "inboxhero:test",
            static key => key,
            TestRealtimeJsonContext.Default.TestRealtimeEvent,
            NullLogger.Instance);
        var hub = new ChannelSubscriberHub<string, TestRealtimeEvent>(backplane: backplane, logger: NullLogger.Instance);

        backplane.EnsureSubscribed("k1", static _ => { });
        backplane.EnsureSubscribed("k2", static _ => { });

        hub.Dispose();
        hub.Dispose();

        subscriber.Received(1).Unsubscribe(
            RedisChannel.Literal("inboxhero:test:k1"),
            Arg.Any<Action<RedisChannel, RedisValue>>(),
            Arg.Any<CommandFlags>());
        subscriber.Received(1).Unsubscribe(
            RedisChannel.Literal("inboxhero:test:k2"),
            Arg.Any<Action<RedisChannel, RedisValue>>(),
            Arg.Any<CommandFlags>());

        // Operations after Dispose are safe no-ops
        backplane.EnsureSubscribed("k3", static _ => { });
        backplane.Unsubscribe("k1");
        backplane.Publish("k1", new TestRealtimeEvent("after-dispose", 0));

        subscriber.DidNotReceive().Subscribe(
            RedisChannel.Literal("inboxhero:test:k3"),
            Arg.Any<Action<RedisChannel, RedisValue>>(),
            Arg.Any<CommandFlags>());
        subscriber.DidNotReceive().Publish(Arg.Any<RedisChannel>(), Arg.Any<RedisValue>(), Arg.Any<CommandFlags>());
    }

    private static ChannelSubscriberHub<string, TestRealtimeEvent> CreateHub(FakeRedisServer bus, string prefix)
    {
        var backplane = new RedisChannelBackplane<string, TestRealtimeEvent>(
            bus.CreateConnection(),
            prefix,
            static key => key,
            TestRealtimeJsonContext.Default.TestRealtimeEvent,
            NullLogger.Instance);
        return new ChannelSubscriberHub<string, TestRealtimeEvent>(backplane: backplane, logger: NullLogger.Instance);
    }

    private static (IConnectionMultiplexer Redis, ISubscriber Subscriber) CreateMockRedis()
    {
        var redis = Substitute.For<IConnectionMultiplexer>();
        var subscriber = Substitute.For<ISubscriber>();
        redis.GetSubscriber(Arg.Any<object?>()).Returns(subscriber);
        return (redis, subscriber);
    }

    private static void AssertSubscribed(ISubscriber subscriber, string channel, int times) =>
        subscriber.Received(times).Subscribe(
            RedisChannel.Literal(channel),
            Arg.Any<Action<RedisChannel, RedisValue>>(),
            Arg.Any<CommandFlags>());

    private static void AssertUnsubscribed(ISubscriber subscriber, string channel, int times) =>
        subscriber.Received(times).Unsubscribe(
            RedisChannel.Literal(channel),
            Arg.Any<Action<RedisChannel, RedisValue>>(),
            Arg.Any<CommandFlags>());

    private static void AssertNotUnsubscribed(ISubscriber subscriber) =>
        subscriber.DidNotReceive().Unsubscribe(
            Arg.Any<RedisChannel>(),
            Arg.Any<Action<RedisChannel, RedisValue>>(),
            Arg.Any<CommandFlags>());

    private static void StubPublishThrows(ISubscriber subscriber, string message) =>
        subscriber
            .Publish(Arg.Any<RedisChannel>(), Arg.Any<RedisValue>(), Arg.Any<CommandFlags>())
            .Throws(new RedisException(message));
}

internal sealed record TestRealtimeEvent(string Name, int Sequence);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TestRealtimeEvent))]
internal sealed partial class TestRealtimeJsonContext : JsonSerializerContext;
