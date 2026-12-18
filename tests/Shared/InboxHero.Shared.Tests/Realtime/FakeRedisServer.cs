namespace InboxHero.Shared.Tests.Realtime;

internal sealed class FakeRedisServer
{
    private readonly ConcurrentDictionary<string, (RedisValue Value, Expiration Expiry)> _kv = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<RedisChannel, List<Action<RedisChannel, RedisValue>>> _subs = new();
    private readonly Lock _subLock = new();
    private int _publishCount;

    public int PublishCount => Volatile.Read(ref _publishCount);

    public bool ContainsKey(string key) => _kv.ContainsKey(key);

    public Expiration? GetExpiry(string key) => _kv.TryGetValue(key, out var entry) ? entry.Expiry : null;

    public string? ReadRawString(string key) => _kv.TryGetValue(key, out var entry) ? entry.Value.ToString() : null;

    public void SetRaw(string key, string rawValue) => _kv[key] = (rawValue, new Expiration(TimeSpan.FromHours(1)));

    public void BroadcastRaw(RedisChannel channel, RedisValue value)
    {
        List<Action<RedisChannel, RedisValue>> snapshot;
        lock (_subLock)
        {
            if (!_subs.TryGetValue(channel, out var list))
            {
                return;
            }

            snapshot = [.. list];
        }

        foreach (var handler in snapshot)
        {
            handler(channel, value);
        }
    }

    public IConnectionMultiplexer CreateConnection()
    {
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        var subscriber = Substitute.For<ISubscriber>();

        db.StringSet(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<Expiration>(), Arg.Any<ValueCondition>(), Arg.Any<CommandFlags>())
            .Returns(callInfo =>
            {
                var key = callInfo.ArgAt<RedisKey>(0).ToString();
                _kv[key] = (callInfo.ArgAt<RedisValue>(1), callInfo.ArgAt<Expiration>(2));
                return true;
            });

        db.StringGet(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>())
            .Returns(callInfo =>
            {
                var key = callInfo.ArgAt<RedisKey>(0).ToString();
                return _kv.TryGetValue(key, out var entry) ? entry.Value : RedisValue.Null;
            });

        subscriber
            .When(s => s.Subscribe(Arg.Any<RedisChannel>(), Arg.Any<Action<RedisChannel, RedisValue>>(), Arg.Any<CommandFlags>()))
            .Do(callInfo =>
            {
                var channel = callInfo.ArgAt<RedisChannel>(0);
                var handler = callInfo.ArgAt<Action<RedisChannel, RedisValue>>(1);
                lock (_subLock)
                {
                    var list = _subs.GetOrAdd(channel, _ => []);
                    list.Add(handler);
                }
            });

        subscriber
            .When(s => s.Unsubscribe(Arg.Any<RedisChannel>(), Arg.Any<Action<RedisChannel, RedisValue>>(), Arg.Any<CommandFlags>()))
            .Do(callInfo =>
            {
                var channel = callInfo.ArgAt<RedisChannel>(0);
                var handler = callInfo.ArgAt<Action<RedisChannel, RedisValue>>(1);
                lock (_subLock)
                {
                    if (_subs.TryGetValue(channel, out var list))
                    {
                        list.Remove(handler);
                    }
                }
            });

        subscriber
            .Publish(Arg.Any<RedisChannel>(), Arg.Any<RedisValue>(), Arg.Any<CommandFlags>())
            .Returns(callInfo =>
            {
                Interlocked.Increment(ref _publishCount);
                BroadcastRaw(callInfo.ArgAt<RedisChannel>(0), callInfo.ArgAt<RedisValue>(1));
                return 1L;
            });

        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(db);
        redis.GetSubscriber(Arg.Any<object?>()).Returns(subscriber);
        return redis;
    }
}
