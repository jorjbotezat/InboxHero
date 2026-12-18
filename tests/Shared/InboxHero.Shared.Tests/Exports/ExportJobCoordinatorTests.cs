using InboxHero.Shared.Tests.Realtime;

namespace InboxHero.Shared.Tests.Exports;

public sealed class ExportJobCoordinatorTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Lifecycle_TransitionsFromQueuedToProcessingToCompletedAndExpired()
    {
        var clock = new TestTimeProvider(BaseTime);
        var coordinator = new ExportJobCoordinator(clock);
        var tenantId = Guid.NewGuid();

        var created = coordinator.CreateJob(tenantId, totalRows: 100);
        created.Status.Should().Be(ExportJobStatus.Queued);
        created.TotalRows.Should().Be(100);
        created.CreatedAt.Should().Be(BaseTime);

        var progress = coordinator.UpdateProgress(tenantId, created.JobId, processedRows: 45);
        progress.Should().NotBeNull();
        progress.Status.Should().Be(ExportJobStatus.Processing);
        progress.ProcessedRows.Should().Be(45);
        progress.TotalRows.Should().Be(100);

        clock.Advance(TimeSpan.FromSeconds(10));
        var expiresAt = clock.GetUtcNow().AddHours(24);
        var completed = coordinator.MarkCompleted(
            tenantId,
            created.JobId,
            "contacts.csv",
            "text/csv",
            2048,
            "/api/contacts/exports/1/download?sig=abc",
            expiresAt,
            processedRows: 100);

        completed.Should().NotBeNull();
        completed.Status.Should().Be(ExportJobStatus.Completed);
        completed.FileName.Should().Be("contacts.csv");
        completed.FileSizeBytes.Should().Be(2048);
        completed.CompletedAt.Should().Be(BaseTime.AddSeconds(10));

        // Tenant isolation: another tenant cannot see this job.
        coordinator.GetSnapshot(Guid.NewGuid(), created.JobId).Should().BeNull();

        clock.Advance(TimeSpan.FromHours(24));
        var expired = coordinator.GetSnapshot(tenantId, created.JobId);
        expired.Should().NotBeNull();
        expired.Status.Should().Be(ExportJobStatus.Expired);
    }

    [Fact]
    public void MarkFailed_SetsErrorAndCompletedAt()
    {
        var clock = new TestTimeProvider(BaseTime);
        var coordinator = new ExportJobCoordinator(clock);
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId);

        var failed = coordinator.MarkFailed(tenantId, job.JobId, "Blob storage unreachable");

        failed.Should().NotBeNull();
        failed.Status.Should().Be(ExportJobStatus.Failed);
        failed.ErrorMessage.Should().Be("Blob storage unreachable");
        failed.CompletedAt.Should().Be(BaseTime);
    }

    [Fact]
    public void UnknownJob_ReturnsNullOnUpdates()
    {
        var coordinator = new ExportJobCoordinator();
        var tenantId = Guid.NewGuid();
        var missingJobId = Guid.NewGuid();

        coordinator.UpdateProgress(tenantId, missingJobId, 10).Should().BeNull();
        coordinator.MarkFailed(tenantId, missingJobId, "err").Should().BeNull();
        coordinator.MarkCompleted(tenantId, missingJobId, "a.csv", "text/csv", 1, "/d", BaseTime).Should().BeNull();
    }

    [Fact]
    public async Task SubscribeAsync_StreamsInitialAndUpdatesUntilTerminal()
    {
        var clock = new TestTimeProvider(BaseTime);
        var coordinator = new ExportJobCoordinator(clock);
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId, totalRows: 50);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var received = new List<ExportJobStatus>();

        var stream = coordinator.SubscribeAsync(tenantId, job.JobId, cts.Token);
        var readTask = Task.Run(async () =>
        {
            await foreach (var snap in stream.WithCancellation(cts.Token))
            {
                received.Add(snap.Status);
            }
        }, cts.Token);

        coordinator.UpdateProgress(tenantId, job.JobId, 25);
        coordinator.MarkCompleted(tenantId, job.JobId, "a.csv", "text/csv", 10, "/dl", BaseTime.AddHours(1), 50);

        await readTask;

        received.Should().Equal(ExportJobStatus.Queued, ExportJobStatus.Processing, ExportJobStatus.Completed);
    }

    [Fact]
    public async Task SubscribeAsync_StopsImmediately_WhenAlreadyTerminal()
    {
        var coordinator = new ExportJobCoordinator();
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId);
        coordinator.MarkFailed(tenantId, job.JobId, "boom");

        var received = new List<ExportJobSnapshot>();
        await foreach (var snap in coordinator.SubscribeAsync(tenantId, job.JobId, CancellationToken.None))
        {
            received.Add(snap);
        }

        received.Should().ContainSingle();
        received[0].Status.Should().Be(ExportJobStatus.Failed);
    }

    [Fact]
    public void CreateJob_ThrowsOnEmptyIds()
    {
        var coordinator = new ExportJobCoordinator();

        var emptyTenant = () => coordinator.CreateJob(Guid.Empty);
        var emptyJob = () => coordinator.CreateJob(Guid.NewGuid(), jobId: Guid.Empty);

        emptyTenant.Should().Throw<ArgumentException>();
        emptyJob.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task Redis_CreateUpdateComplete_SupportsCrossReplicaPollingAndSse()
    {
        var clock = new TestTimeProvider(BaseTime);
        var fakeRedis = new FakeRedisServer();
        using var replica1 = new ExportJobCoordinator(clock, fakeRedis.CreateConnection(), keyPrefix: "Contacts");
        using var replica2 = new ExportJobCoordinator(clock, fakeRedis.CreateConnection(), keyPrefix: "contacts");

        var tenantId = Guid.NewGuid();
        var created = replica1.CreateJob(tenantId, totalRows: 100);

        fakeRedis.ContainsKey($"inboxhero:exports:contacts:job:{tenantId:N}:{created.JobId:N}").Should().BeTrue();
        fakeRedis.GetExpiry($"inboxhero:exports:contacts:job:{tenantId:N}:{created.JobId:N}").Should().Be(new Expiration(ExportJobCoordinator.DefaultRetention));

        // Replica 2 can poll snapshot created by Replica 1 via Redis
        var polled = replica2.GetSnapshot(tenantId, created.JobId);
        polled.Should().NotBeNull();
        polled.Status.Should().Be(ExportJobStatus.Queued);

        // Replica 2 subscribes to SSE and receives updates published by Replica 1
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var received = new List<ExportJobStatus>();
        var stream = replica2.SubscribeAsync(tenantId, created.JobId, cts.Token);
        var readTask = Task.Run(async () =>
        {
            await foreach (var snap in stream.WithCancellation(cts.Token))
            {
                received.Add(snap.Status);
            }
        }, TestContext.Current.CancellationToken);

        replica1.UpdateProgress(tenantId, created.JobId, processedRows: 50);
        replica1.MarkCompleted(
            tenantId,
            created.JobId,
            "contacts.csv",
            "text/csv",
            1024,
            "/api/exports/contacts/dl",
            BaseTime.AddHours(24),
            processedRows: 100);

        await readTask;

        received.Should().Equal(ExportJobStatus.Queued, ExportJobStatus.Processing, ExportJobStatus.Completed);
        replica2.GetSnapshot(tenantId, created.JobId)?.Status.Should().Be(ExportJobStatus.Completed);
    }

    [Fact]
    public void Redis_GetSnapshot_TransitionsCompletedToExpired_AndPersistsToRedis()
    {
        var clock = new TestTimeProvider(BaseTime);
        var fakeRedis = new FakeRedisServer();
        using var replica1 = new ExportJobCoordinator(clock, fakeRedis.CreateConnection(), keyPrefix: "segments");
        using var replica2 = new ExportJobCoordinator(clock, fakeRedis.CreateConnection(), keyPrefix: "segments");

        var tenantId = Guid.NewGuid();
        var job = replica1.CreateJob(tenantId, totalRows: 10);
        replica1.MarkCompleted(tenantId, job.JobId, "seg.csv", "text/csv", 128, "/dl", BaseTime.AddHours(1), 10);

        clock.Advance(TimeSpan.FromHours(1));

        var expired = replica2.GetSnapshot(tenantId, job.JobId);
        expired.Should().NotBeNull();
        expired.Status.Should().Be(ExportJobStatus.Expired);

        // Verify Expired state was persisted back into Redis
        var redisKey = $"inboxhero:exports:segments:job:{tenantId:N}:{job.JobId:N}";
        fakeRedis.ReadRawString(redisKey).Should().Contain("\"status\":\"Expired\"");
    }

    [Fact]
    public async Task Redis_WhenRedisThrows_FallsBackToBoundedInMemoryStore()
    {
        var clock = new TestTimeProvider(BaseTime);
        var redis = CreateThrowingRedis();

        using var coordinator = new ExportJobCoordinator(clock, redis, keyPrefix: "analytics", logger: NullLogger<ExportJobCoordinator>.Instance);
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId, totalRows: 20);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var statuses = new List<ExportJobStatus>();
        var stream = coordinator.SubscribeAsync(tenantId, job.JobId, cts.Token);
        var readTask = Task.Run(async () =>
        {
            await foreach (var snap in stream.WithCancellation(cts.Token))
            {
                statuses.Add(snap.Status);
            }
        }, TestContext.Current.CancellationToken);

        coordinator.UpdateProgress(tenantId, job.JobId, 10);
        coordinator.MarkFailed(tenantId, job.JobId, "fallback-error");
        await readTask;

        statuses.Should().Equal(ExportJobStatus.Queued, ExportJobStatus.Processing, ExportJobStatus.Failed);
        coordinator.GetSnapshot(tenantId, job.JobId)?.ErrorMessage.Should().Be("fallback-error");
    }

    [Fact]
    public void InMemoryFallback_EvictsExpiredFirst_ThenOldestWhenAtCapacity()
    {
        var clock = new TestTimeProvider(BaseTime);
        using var coordinator = new ExportJobCoordinator(
            clock,
            redis: null,
            keyPrefix: "contacts",
            retention: TimeSpan.FromMinutes(10),
            maxInMemoryEntries: 2);
        var tenantId = Guid.NewGuid();

        var job1 = coordinator.CreateJob(tenantId);
        clock.Advance(TimeSpan.FromMinutes(1));
        var job2 = coordinator.CreateJob(tenantId);

        // Touch job1 so job2 becomes the oldest entry
        clock.Advance(TimeSpan.FromMinutes(1));
        coordinator.UpdateProgress(tenantId, job1.JobId, 5);

        // Inserting job3 at capacity=2 evicts oldest (job2) while keeping job1
        var job3 = coordinator.CreateJob(tenantId);
        coordinator.GetSnapshot(tenantId, job2.JobId).Should().BeNull();
        coordinator.GetSnapshot(tenantId, job1.JobId).Should().NotBeNull();
        coordinator.GetSnapshot(tenantId, job3.JobId).Should().NotBeNull();

        // Advance past retention so job1 and job3 expire; inserting job4 evicts expired entries cleanly
        clock.Advance(TimeSpan.FromMinutes(11));
        var job4 = coordinator.CreateJob(tenantId);

        coordinator.GetSnapshot(tenantId, job1.JobId).Should().BeNull();
        coordinator.GetSnapshot(tenantId, job3.JobId).Should().BeNull();
        coordinator.GetSnapshot(tenantId, job4.JobId).Should().NotBeNull();
    }

    [Fact]
    public void Redis_CorruptedSnapshotJson_ReturnsNullGracefully()
    {
        var fakeRedis = new FakeRedisServer();
        using var coordinator = new ExportJobCoordinator(
            new TestTimeProvider(BaseTime),
            fakeRedis.CreateConnection(),
            keyPrefix: "contacts",
            logger: NullLogger<ExportJobCoordinator>.Instance);

        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        fakeRedis.SetRaw($"inboxhero:exports:contacts:job:{tenantId:N}:{jobId:N}", "{corrupt-json");

        coordinator.GetSnapshot(tenantId, jobId).Should().BeNull();
    }

    [Fact]
    public void Constructor_ThrowsOnInvalidArguments()
    {
        var emptyPrefix = () => new ExportJobCoordinator(keyPrefix: " ");
        var badCapacity = () => new ExportJobCoordinator(maxInMemoryEntries: 0);
        var badRetention = () => new ExportJobCoordinator(retention: TimeSpan.Zero);

        emptyPrefix.Should().Throw<ArgumentException>();
        badCapacity.Should().Throw<ArgumentOutOfRangeException>();
        badRetention.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static IConnectionMultiplexer CreateThrowingRedis()
    {
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        var subscriber = Substitute.For<ISubscriber>();

        db.StringSet(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<Expiration>(), Arg.Any<ValueCondition>(), Arg.Any<CommandFlags>())
            .Throws(new RedisException("Redis write failed"));
        db.StringGet(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>())
            .Throws(new RedisException("Redis read failed"));
        subscriber.Publish(Arg.Any<RedisChannel>(), Arg.Any<RedisValue>(), Arg.Any<CommandFlags>())
            .Throws(new RedisException("Redis publish failed"));
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(db);
        redis.GetSubscriber(Arg.Any<object?>()).Returns(subscriber);
        return redis;
    }
}
