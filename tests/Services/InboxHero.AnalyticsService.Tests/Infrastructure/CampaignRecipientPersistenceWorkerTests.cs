namespace InboxHero.AnalyticsService.Tests.Infrastructure;

public sealed class CampaignRecipientPersistenceWorkerTests
{
    private static AnalyticsDbContext CreateDbContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new AnalyticsDbContext(options);
    }

    private static IServiceScopeFactory CreateScopeFactory(string dbName)
    {
        var services = new ServiceCollection();
        services.AddDbContext<AnalyticsDbContext>(o => o.UseInMemoryDatabase(dbName));
        var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IServiceScopeFactory>();
    }

    [Fact]
    public async Task Queue_DeduplicatesPendingItems_AndAllowsReEnqueueAfterMarkCompleted()
    {
        var queue = new CampaignRecipientPersistenceQueue(capacity: 16);
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var evt = CreateDomainEvent(campaignId, tenantId);

        await queue.EnqueueAsync(evt, TestContext.Current.CancellationToken);
        await queue.EnqueueAsync(evt, TestContext.Current.CancellationToken);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await using var enumerator = queue.DequeueAllAsync(cts.Token).GetAsyncEnumerator(cts.Token);

        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(evt);

        queue.MarkCompleted(tenantId, campaignId);

        await queue.EnqueueAsync(evt, TestContext.Current.CancellationToken);
        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(evt);
    }

    [Fact]
    public async Task ProcessItemAsync_WhenSnapshotMissing_SkipsAndMarksCompleted()
    {
        var dbName = Guid.NewGuid().ToString();
        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();
        var redis = Substitute.For<IConnectionMultiplexer>();
        var worker = new CampaignRecipientPersistenceWorker(
            queue,
            CreateScopeFactory(dbName),
            redis,
            NullLogger<CampaignRecipientPersistenceWorker>.Instance);

        var evt = CreateDomainEvent(Guid.NewGuid(), Guid.NewGuid());

        await worker.ProcessItemAsync(evt, TestContext.Current.CancellationToken);

        queue.Received(1).MarkCompleted(evt.TenantId, evt.Id);
    }

    [Fact]
    public async Task ProcessItemAsync_WhenRecipientsAlreadyPersisted_SkipsAndMarksCompleted()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        await using (var db = CreateDbContext(dbName))
        {
            db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, recipientsPersisted: true));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();
        var redis = Substitute.For<IConnectionMultiplexer>();
        var worker = new CampaignRecipientPersistenceWorker(
            queue,
            CreateScopeFactory(dbName),
            redis,
            NullLogger<CampaignRecipientPersistenceWorker>.Instance);

        var evt = CreateDomainEvent(campaignId, tenantId);

        await worker.ProcessItemAsync(evt, TestContext.Current.CancellationToken);

        queue.Received(1).MarkCompleted(tenantId, campaignId);
    }

    [Fact]
    public async Task ProcessItemAsync_WhenPersistenceFails_LogsErrorAndMarksCompleted()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        await using (var db = CreateDbContext(dbName))
        {
            db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, recipientsPersisted: false));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();
        var redis = Substitute.For<IConnectionMultiplexer>();
        var worker = new CampaignRecipientPersistenceWorker(
            queue,
            CreateScopeFactory(dbName),
            redis,
            NullLogger<CampaignRecipientPersistenceWorker>.Instance);

        var evt = CreateDomainEvent(campaignId, tenantId);

        // InMemory DbContext does not support relational OpenConnectionAsync; worker must catch and mark completed.
        await worker.ProcessItemAsync(evt, TestContext.Current.CancellationToken);

        queue.Received(1).MarkCompleted(tenantId, campaignId);
    }

    [Fact]
    public void TryParseContact_ValidatesJsonAndContactId()
    {
        var validId = Guid.NewGuid();
        var validJson = JsonSerializer.Serialize(new ContactSearchDocument
        {
            Id = validId,
            TenantId = Guid.NewGuid(),
            Email = "alice@example.com",
            FirstName = "Alice",
            CreatedAt = DateTime.UtcNow
        });

        var emptyIdJson = JsonSerializer.Serialize(new ContactSearchDocument
        {
            Id = Guid.Empty,
            TenantId = Guid.NewGuid(),
            Email = "empty@example.com",
            FirstName = "Empty",
            CreatedAt = DateTime.UtcNow
        });

        CampaignRecipientPersistenceWorker.TryParseContact(validJson)!.Id.Should().Be(validId);
        CampaignRecipientPersistenceWorker.TryParseContact(emptyIdJson).Should().BeNull();
        CampaignRecipientPersistenceWorker.TryParseContact("   ").Should().BeNull();
        CampaignRecipientPersistenceWorker.TryParseContact(RedisValue.Null).Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_ProcessesEnqueuedEventAndStopsCleanly()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        await using (var db = CreateDbContext(dbName))
        {
            db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, recipientsPersisted: true));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var queue = new CampaignRecipientPersistenceQueue();
        var redis = Substitute.For<IConnectionMultiplexer>();
        var worker = new CampaignRecipientPersistenceWorker(
            queue,
            CreateScopeFactory(dbName),
            redis,
            NullLogger<CampaignRecipientPersistenceWorker>.Instance);

        var evt = CreateDomainEvent(campaignId, tenantId);
        await queue.EnqueueAsync(evt, TestContext.Current.CancellationToken);

        await worker.StartAsync(TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        await worker.StopAsync(TestContext.Current.CancellationToken);

        // After MarkCompleted, the same event can be re-enqueued without being deduplicated.
        await queue.EnqueueAsync(evt, TestContext.Current.CancellationToken);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await using var enumerator = queue.DequeueAllAsync(cts.Token).GetAsyncEnumerator(cts.Token);
        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(evt);
    }

    [Fact]
    public async Task Queue_WhenEnqueueCanceled_RemovesPendingKeyAndAllowsRetry()
    {
        var queue = new CampaignRecipientPersistenceQueue(capacity: 1);
        var tenantId = Guid.NewGuid();
        var first = CreateDomainEvent(Guid.NewGuid(), tenantId);
        var second = CreateDomainEvent(Guid.NewGuid(), tenantId);

        await queue.EnqueueAsync(first, TestContext.Current.CancellationToken);

        using var canceledCts = new CancellationTokenSource();
        await canceledCts.CancelAsync();

        var act = async () => await queue.EnqueueAsync(second, canceledCts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();

        // Drain the first item so capacity opens up, then verify the second item can be enqueued
        // (proving the catch block removed it from the pending set).
        using var readCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await using var enumerator = queue.DequeueAllAsync(readCts.Token).GetAsyncEnumerator(readCts.Token);
        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(first);

        await queue.EnqueueAsync(second, TestContext.Current.CancellationToken);
        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(second);
    }

    [Fact]
    public async Task ProcessItemAsync_WhenSnapshotPending_StagesValidContactsCommitsAndUpdatesSnapshot()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var snapshotCreatedAt = DateTimeOffset.UtcNow.AddMinutes(-5);

        await using (var db = CreateDbContext(dbName))
        {
            var snapshot = CreateSnapshot(tenantId, campaignId, recipientsPersisted: false);
            snapshot.CreatedAt = snapshotCreatedAt;
            db.CampaignSnapshots.Add(snapshot);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var validContact1 = new ContactSearchDocument
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Email = "alice@example.com",
            FirstName = "Alice",
            CreatedAt = DateTime.UtcNow
        };
        var validContact2 = new ContactSearchDocument
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Email = "bob@example.com",
            FirstName = "Bob",
            CreatedAt = DateTime.UtcNow
        };
        var emptyIdContact = new ContactSearchDocument
        {
            Id = Guid.Empty,
            TenantId = tenantId,
            Email = "invalid@example.com",
            FirstName = "Invalid",
            CreatedAt = DateTime.UtcNow
        };

        var redisDb = Substitute.For<IDatabase>();
        redisDb.HashScan("contacts-key", Arg.Any<RedisValue>(), Arg.Any<int>(), Arg.Any<long>(), Arg.Any<int>(), Arg.Any<CommandFlags>())
            .Returns([
                new HashEntry("c1", JsonSerializer.Serialize(validContact1)),
                new HashEntry("empty", "   "),
                new HashEntry("zero-id", JsonSerializer.Serialize(emptyIdContact)),
                new HashEntry("c2", JsonSerializer.Serialize(validContact2))
            ]);

        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(redisDb);

        var fakeConnection = new RecordingDbConnection(scalarResult: 2L);
        var connectionClosed = false;
        var stagedRows = new List<CampaignRecipientPersistenceWorker.RecipientStageRow>();

        Task CloseConnectionAsync()
        {
            connectionClosed = true;
            return Task.CompletedTask;
        }

        Task<(DbConnection Connection, Func<Task> CloseAsync)> OpenConnectionAsync(
            AnalyticsDbContext dbContext,
            CancellationToken cancellationToken) =>
            Task.FromResult<(DbConnection, Func<Task>)>((fakeConnection, CloseConnectionAsync));

        Task StageRowsAsync(
            DbConnection connection,
            IEnumerable<CampaignRecipientPersistenceWorker.RecipientStageRow> rows,
            CancellationToken cancellationToken)
        {
            stagedRows.AddRange(rows);
            return Task.CompletedTask;
        }

        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();
        var worker = new CampaignRecipientPersistenceWorker(
            queue,
            CreateScopeFactory(dbName),
            redis,
            NullLogger<CampaignRecipientPersistenceWorker>.Instance,
            OpenConnectionAsync,
            StageRowsAsync);

        var evt = CreateDomainEvent(campaignId, tenantId);

        await worker.ProcessItemAsync(evt, TestContext.Current.CancellationToken);

        stagedRows.Should().HaveCount(2);
        stagedRows.Select(r => r.ContactId).Should().BeEquivalentTo([validContact1.Id, validContact2.Id]);
        stagedRows.Should().AllSatisfy(r =>
        {
            r.Id.Should().NotBeEmpty();
            r.CampaignId.Should().Be(campaignId);
            r.TenantId.Should().Be(tenantId);
            r.CreatedAt.Should().Be(snapshotCreatedAt);
            r.ContactJson.Should().NotBeNullOrWhiteSpace();
        });

        fakeConnection.ExecutedCommands.Should().HaveCount(4);
        fakeConnection.ExecutedCommands[0].CommandText.Should().Contain("CREATE TEMP TABLE _stage_recipients");
        fakeConnection.ExecutedCommands[1].CommandText.Should().Contain("ON CONFLICT (\"CampaignId\", \"ContactId\") DO NOTHING");
        fakeConnection.ExecutedCommands[2].CommandText.Should().Contain("SELECT COUNT(*)");
        fakeConnection.ExecutedCommands[2].Parameters["campaignId"].Should().Be(campaignId);
        fakeConnection.ExecutedCommands[2].Parameters["tenantId"].Should().Be(tenantId);
        fakeConnection.ExecutedCommands[3].CommandText.Should().Contain("UPDATE \"CampaignSnapshots\"");
        fakeConnection.ExecutedCommands[3].Parameters["recipientCount"].Should().Be(2);
        fakeConnection.ExecutedCommands[3].Parameters["campaignId"].Should().Be(campaignId);
        fakeConnection.ExecutedCommands[3].Parameters["tenantId"].Should().Be(tenantId);

        fakeConnection.Committed.Should().BeTrue();
        connectionClosed.Should().BeTrue();
        queue.Received(1).MarkCompleted(tenantId, campaignId);
    }

    [Fact]
    public async Task ProcessItemAsync_WhenStoppingTokenCanceled_RethrowsAndMarksCompleted()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        await using (var db = CreateDbContext(dbName))
        {
            db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, recipientsPersisted: false));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var cts = new CancellationTokenSource();
        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();
        var redis = Substitute.For<IConnectionMultiplexer>();
        var worker = new CampaignRecipientPersistenceWorker(
            queue,
            CreateScopeFactory(dbName),
            redis,
            NullLogger<CampaignRecipientPersistenceWorker>.Instance,
            async (_, ct) =>
            {
                await cts.CancelAsync();
                ct.ThrowIfCancellationRequested();
                throw new InvalidOperationException("Unreachable");
            },
            (_, _, _) => Task.CompletedTask);

        var evt = CreateDomainEvent(campaignId, tenantId);

        var act = async () => await worker.ProcessItemAsync(evt, cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();

        queue.Received(1).MarkCompleted(tenantId, campaignId);
    }

    private sealed record RecordedCommand(string CommandText, Dictionary<string, object?> Parameters);

    private sealed class RecordingDbConnection(object scalarResult) : DbConnection
    {
        private ConnectionState _state = ConnectionState.Open;

        public List<RecordedCommand> ExecutedCommands { get; } = [];
        public bool Committed { get; private set; }

        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "analytics";
        public override string DataSource => "fake";
        public override string ServerVersion => "17.0";
        public override ConnectionState State => _state;

        public override void ChangeDatabase(string databaseName) { }
        public override void Close() => _state = ConnectionState.Closed;
        public override void Open() => _state = ConnectionState.Open;

        protected override DbTransaction BeginDbTransaction(System.Data.IsolationLevel isolationLevel) =>
            new RecordingDbTransaction(this, isolationLevel);

        protected override DbCommand CreateDbCommand() =>
            new RecordingDbCommand(this, scalarResult);

        internal void MarkCommitted() => Committed = true;
    }

    private sealed class RecordingDbTransaction(RecordingDbConnection connection, System.Data.IsolationLevel isolationLevel) : DbTransaction
    {
        public override System.Data.IsolationLevel IsolationLevel => isolationLevel;
        protected override DbConnection DbConnection => connection;
        public override void Commit() => connection.MarkCommitted();
        public override void Rollback() { }
    }

    private sealed class RecordingDbCommand(RecordingDbConnection connection, object scalarResult) : DbCommand
    {
        private readonly RecordingDbParameterCollection _parameters = new();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; } = CommandType.Text;
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => _parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }
        public override void Prepare() { }

        public override int ExecuteNonQuery()
        {
            Record();
            return 1;
        }

        public override object ExecuteScalar()
        {
            Record();
            return scalarResult;
        }

        protected override DbParameter CreateDbParameter() => new RecordingDbParameter();

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
            throw new NotSupportedException();

        private void Record()
        {
            var snapshot = _parameters.Items.ToDictionary(p => p.ParameterName, p => p.Value);
            connection.ExecutedCommands.Add(new RecordedCommand(CommandText, snapshot));
        }
    }

    private sealed class RecordingDbParameterCollection : DbParameterCollection
    {
        public List<DbParameter> Items { get; } = [];
        public override int Count => Items.Count;
        public override object SyncRoot => Items;

        public override int Add(object value)
        {
            Items.Add((DbParameter)value);
            return Items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var value in values)
            {
                Add(value);
            }
        }

        public override void Clear() => Items.Clear();
        public override bool Contains(object value) => Items.Contains((DbParameter)value);
        public override bool Contains(string value) => Items.Any(p => p.ParameterName == value);
        public override void CopyTo(Array array, int index) => ((ICollection)Items).CopyTo(array, index);
        public override IEnumerator GetEnumerator() => Items.GetEnumerator();
        public override int IndexOf(object value) => Items.IndexOf((DbParameter)value);
        public override int IndexOf(string parameterName) => Items.FindIndex(p => p.ParameterName == parameterName);
        public override void Insert(int index, object value) => Items.Insert(index, (DbParameter)value);
        public override void Remove(object value) => Items.Remove((DbParameter)value);
        public override void RemoveAt(int index) => Items.RemoveAt(index);
        public override void RemoveAt(string parameterName) => Items.RemoveAll(p => p.ParameterName == parameterName);
        protected override DbParameter GetParameter(int index) => Items[index];
        protected override DbParameter GetParameter(string parameterName) => Items.First(p => p.ParameterName == parameterName);
        protected override void SetParameter(int index, DbParameter value) => Items[index] = value;
        protected override void SetParameter(string parameterName, DbParameter value) => Items[IndexOf(parameterName)] = value;
    }

    private sealed class RecordingDbParameter : DbParameter
    {
        public override DbType DbType { get; set; }
        public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;
        public override bool IsNullable { get; set; }
        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;
        public override int Size { get; set; }
        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;
        public override bool SourceColumnNullMapping { get; set; }
        public override object? Value { get; set; }
        public override void ResetDbType() { }
    }

    private static CampaignStartedDomainEvent CreateDomainEvent(Guid campaignId, Guid tenantId) =>
        new(
            campaignId,
            tenantId,
            "meta-key",
            "contacts-key",
            "pending-key",
            "segment-key",
            "template-key",
            "links-key");

    private static CampaignSnapshot CreateSnapshot(Guid tenantId, Guid campaignId, bool recipientsPersisted) =>
        new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CampaignId = campaignId,
            CampaignName = "Test",
            FromName = "InboxHero",
            FromEmail = "hello@inboxhero.io",
            Subject = "Subject",
            SegmentId = Guid.NewGuid(),
            SegmentName = "All",
            SegmentCriteriaJson = "{}",
            TemplateId = Guid.NewGuid(),
            HtmlTemplate = "<p>Hi</p>",
            RecipientCount = recipientsPersisted ? 10 : 0,
            RecipientsPersisted = recipientsPersisted,
            CreatedAt = DateTimeOffset.UtcNow
        };
}
