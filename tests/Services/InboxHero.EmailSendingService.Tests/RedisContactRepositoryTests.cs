using FluentAssertions;
using InboxHero.EmailSendingService.Infrastructure;
using NSubstitute;
using StackExchange.Redis;
using Xunit;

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

        // Act
        await repository.DeleteCampaignCacheAsync(
            contactsKey, pendingKey, htmlTemplateKey, metadataKey, linksKey);

        // Assert - pendingKey deleted immediately
        await db.Received(1).KeyDeleteAsync(
            (RedisKey)pendingKey,
            Arg.Any<CommandFlags>());

        // Assert - other keys were NOT deleted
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

        // Assert - remaining keys expired via pipelined batch with 1-hour TTL
        var expectedTtl = TimeSpan.FromHours(1);
        _ = batch.Received(1).KeyExpireAsync((RedisKey)contactsKey, expectedTtl, Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>());
        _ = batch.Received(1).KeyExpireAsync((RedisKey)htmlTemplateKey, expectedTtl, Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>());
        _ = batch.Received(1).KeyExpireAsync((RedisKey)metadataKey, expectedTtl, Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>());
        _ = batch.Received(1).KeyExpireAsync((RedisKey)linksKey, expectedTtl, Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>());
        batch.Received(1).Execute();
    }
}
