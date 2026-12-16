namespace InboxHero.EmailSendingService.Tests;

public sealed class RedisContactRepositoryTests
{
    [Fact]
    public async Task DeleteCampaignCacheAsync_DeletesPendingKeyImmediatelyAndExpiresRemainingKeysWith1HourTtl()
    {
        // Arrange
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        var batch = Substitute.For<IBatch>();

        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(db);
        db.CreateBatch(Arg.Any<object>()).Returns(batch);

        db.KeyDeleteAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>())
            .Returns(Task.FromResult(true));

        batch.KeyExpireAsync(Arg.Any<RedisKey>(), Arg.Any<TimeSpan?>(), Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>())
            .Returns(Task.FromResult(true));

        var repository = new RedisContactRepository(redis);

        const string contactsKey = "campaign:123:contacts";
        const string pendingKey = "campaign:123:pending";
        const string htmlTemplateKey = "campaign:123:template";
        const string metadataKey = "campaign:123:metadata";
        const string linksKey = "campaign:123:links";
        const string segmentedKey = "campaign:segmentation:tenant1:segment1";

        // Act
        await repository.DeleteCampaignCacheAsync(
            contactsKey, pendingKey, htmlTemplateKey, metadataKey, linksKey, segmentedKey, TestContext.Current.CancellationToken);

        // Assert - pendingKey and inflightKey deleted immediately
        await db.Received(1).KeyDeleteAsync(
            (RedisKey)pendingKey,
            Arg.Any<CommandFlags>());
        await db.Received(1).KeyDeleteAsync(
            (RedisKey)RedisContactRepository.GetInFlightKey(pendingKey),
            Arg.Any<CommandFlags>());

        // Assert - other keys (including segmentedKey) were NOT deleted
        await db.DidNotReceive().KeyDeleteAsync(
            (RedisKey)contactsKey,
            Arg.Any<CommandFlags>());
        await db.DidNotReceive().KeyDeleteAsync(
            (RedisKey)htmlTemplateKey,
            Arg.Any<CommandFlags>());
        await db.DidNotReceive().KeyDeleteAsync(
            (RedisKey)metadataKey,
            Arg.Any<CommandFlags>());
        await db.DidNotReceive().KeyDeleteAsync(
            (RedisKey)linksKey,
            Arg.Any<CommandFlags>());
        await db.DidNotReceive().KeyDeleteAsync(
            (RedisKey)segmentedKey,
            Arg.Any<CommandFlags>());

        // Assert - remaining keys (including segmentedKey) expired via pipelined batch with 1-hour TTL
        var expectedTtl = TimeSpan.FromHours(1);
        _ = batch.Received(1).KeyExpireAsync((RedisKey)contactsKey, expectedTtl, Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>());
        _ = batch.Received(1).KeyExpireAsync((RedisKey)htmlTemplateKey, expectedTtl, Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>());
        _ = batch.Received(1).KeyExpireAsync((RedisKey)metadataKey, expectedTtl, Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>());
        _ = batch.Received(1).KeyExpireAsync((RedisKey)linksKey, expectedTtl, Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>());
        _ = batch.Received(1).KeyExpireAsync((RedisKey)segmentedKey, expectedTtl, Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>());
        batch.Received(1).Execute();
    }

    [Fact]
    public async Task ClaimNextBatchAsync_ExecutesAtomicLuaClaimScriptAndFetchesContacts()
    {
        // Arrange
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(db);

        const string contactsKey = "campaign:123:contacts";
        const string pendingKey = "campaign:123:pending";
        var inflightKey = RedisContactRepository.GetInFlightKey(pendingKey);
        const int batchSize = 250;

        var contactId = Guid.NewGuid();
        var contactDoc = new ContactSearchDocument
        {
            Id = contactId,
            TenantId = Guid.NewGuid(),
            Email = "user@example.com",
            FirstName = "Test",
            CreatedAt = DateTime.UtcNow
        };
        var contactJson = JsonSerializer.Serialize(contactDoc);

        db.ScriptEvaluateAsync(
            Arg.Any<string>(),
            Arg.Is<RedisKey[]>(keys => keys.Length == 2 && keys[0] == pendingKey && keys[1] == inflightKey),
            Arg.Is<RedisValue[]>(vals => vals.Length == 1 && (int)vals[0] == batchSize),
            Arg.Any<CommandFlags>())
            .Returns(Task.FromResult(RedisResult.Create((RedisValue[])[contactId.ToString()])));

        db.HashGetAsync(contactsKey, Arg.Any<RedisValue[]>(), Arg.Any<CommandFlags>())
            .Returns(Task.FromResult((RedisValue[])[contactJson]));

        var repository = new RedisContactRepository(redis);

        // Act
        var result = await repository.ClaimNextBatchAsync(contactsKey, pendingKey, batchSize, TestContext.Current.CancellationToken);

        // Assert
        result.Should().HaveCount(1);
        result[0].Id.Should().Be(contactId);
        result[0].Email.Should().Be("user@example.com");

        await db.Received(1).ScriptEvaluateAsync(
            Arg.Any<string>(),
            Arg.Is<RedisKey[]>(keys => keys.Length == 2 && keys[0] == pendingKey && keys[1] == inflightKey),
            Arg.Is<RedisValue[]>(vals => vals.Length == 1 && (int)vals[0] == batchSize),
            Arg.Any<CommandFlags>());

        await db.Received(1).HashGetAsync(
            contactsKey,
            Arg.Is<RedisValue[]>(vals => vals.Length == 1 && vals[0] == contactId.ToString()),
            Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task ClaimNextBatchAsync_WhenContactMissingInHash_RemovesUnresolvableIdFromInFlightSet()
    {
        // Arrange
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(db);

        const string contactsKey = "campaign:123:contacts";
        const string pendingKey = "campaign:123:pending";
        var inflightKey = RedisContactRepository.GetInFlightKey(pendingKey);

        var validId = Guid.NewGuid();
        var missingId = Guid.NewGuid();
        var validDoc = new ContactSearchDocument
        {
            Id = validId,
            TenantId = Guid.NewGuid(),
            Email = "valid@example.com",
            FirstName = "Valid",
            CreatedAt = DateTime.UtcNow
        };

        db.ScriptEvaluateAsync(
            Arg.Any<string>(),
            Arg.Any<RedisKey[]>(),
            Arg.Any<RedisValue[]>(),
            Arg.Any<CommandFlags>())
            .Returns(Task.FromResult(RedisResult.Create((RedisValue[])[validId.ToString(), missingId.ToString()])));

        db.HashGetAsync(contactsKey, Arg.Any<RedisValue[]>(), Arg.Any<CommandFlags>())
            .Returns(Task.FromResult((RedisValue[])[JsonSerializer.Serialize(validDoc), RedisValue.Null]));

        var repository = new RedisContactRepository(redis);

        // Act
        var result = await repository.ClaimNextBatchAsync(contactsKey, pendingKey, 250, TestContext.Current.CancellationToken);

        // Assert
        result.Should().ContainSingle(c => c.Id == validId);
        await db.Received(1).SetRemoveAsync(
            (RedisKey)inflightKey,
            Arg.Is<RedisValue[]>(vals => vals.Length == 1 && vals[0] == missingId.ToString()),
            Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task ClaimNextBatchAsync_WhenNoContactsClaimed_ReturnsEmptyListWithoutCallingHashGet()
    {
        // Arrange
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(db);

        const string contactsKey = "campaign:123:contacts";
        const string pendingKey = "campaign:123:pending";

        db.ScriptEvaluateAsync(
            Arg.Any<string>(),
            Arg.Any<RedisKey[]>(),
            Arg.Any<RedisValue[]>(),
            Arg.Any<CommandFlags>())
            .Returns(Task.FromResult(RedisResult.Create(Array.Empty<RedisValue>())));

        var repository = new RedisContactRepository(redis);

        // Act
        var result = await repository.ClaimNextBatchAsync(contactsKey, pendingKey, 100, TestContext.Current.CancellationToken);

        // Assert
        result.Should().BeEmpty();
        await db.DidNotReceive().HashGetAsync(contactsKey, Arg.Any<RedisValue[]>(), Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task AcknowledgeContactsAsync_RemovesCompletedIdsFromInFlightSet()
    {
        // Arrange
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(db);

        const string pendingKey = "campaign:123:pending";
        var inflightKey = RedisContactRepository.GetInFlightKey(pendingKey);
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();

        var repository = new RedisContactRepository(redis);

        // Act
        await repository.AcknowledgeContactsAsync(pendingKey, [id1, id2], TestContext.Current.CancellationToken);

        // Assert
        await db.Received(1).SetRemoveAsync(
            (RedisKey)inflightKey,
            Arg.Is<RedisValue[]>(vals => vals.Length == 2 && vals[0] == id1.ToString() && vals[1] == id2.ToString()),
            Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task AcknowledgeContactsAsync_WhenEmpty_DoesNotCallRedis()
    {
        // Arrange
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(db);

        var repository = new RedisContactRepository(redis);

        // Act
        await repository.AcknowledgeContactsAsync("campaign:123:pending", [], TestContext.Current.CancellationToken);

        // Assert
        await db.DidNotReceive().SetRemoveAsync(
            Arg.Any<RedisKey>(),
            Arg.Any<RedisValue[]>(),
            Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task RequeueInFlightContactsAsync_ExecutesLuaScriptAndReturnsRequeuedCount()
    {
        // Arrange
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(db);

        const string pendingKey = "campaign:123:pending";
        var inflightKey = RedisContactRepository.GetInFlightKey(pendingKey);

        db.ScriptEvaluateAsync(
            Arg.Any<string>(),
            Arg.Is<RedisKey[]>(keys => keys.Length == 2 && keys[0] == pendingKey && keys[1] == inflightKey),
            Arg.Any<RedisValue[]>(),
            Arg.Any<CommandFlags>())
            .Returns(Task.FromResult(RedisResult.Create(42L)));

        var repository = new RedisContactRepository(redis);

        // Act
        var requeued = await repository.RequeueInFlightContactsAsync(pendingKey, TestContext.Current.CancellationToken);

        // Assert
        requeued.Should().Be(42L);
        await db.Received(1).ScriptEvaluateAsync(
            Arg.Any<string>(),
            Arg.Is<RedisKey[]>(keys => keys.Length == 2 && keys[0] == pendingKey && keys[1] == inflightKey),
            Arg.Any<RedisValue[]>(),
            Arg.Any<CommandFlags>());
    }
}
