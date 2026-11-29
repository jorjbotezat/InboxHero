using FluentAssertions;

using InboxHero.Shared.Realtime;

using Xunit;

namespace InboxHero.Shared.Tests.Realtime;

public sealed class ChannelSubscriberHubTests
{
    [Fact]
    public void HasSubscribers_ReturnsFalse_WhenNoSubscribersExist()
    {
        var hub = new ChannelSubscriberHub<string, int>();

        hub.HasSubscribers("missing").Should().BeFalse();
        hub.Publish("missing", 42);
    }

    [Fact]
    public async Task SubscribeAsync_ReceivesPublishedItems_AndCleansUpOnCancel()
    {
        var hub = new ChannelSubscriberHub<string, string>(capacity: 8, removeEmptyKey: true);
        using var cts = new CancellationTokenSource();

        var received = new List<string>();
        var stream = hub.SubscribeAsync("campaign-1", cts.Token);
        hub.HasSubscribers("campaign-1").Should().BeTrue();

        var readTask = Task.Run(async () =>
        {
            await foreach (var item in stream.WithCancellation(cts.Token))
            {
                received.Add(item);
                if (received.Count == 2)
                {
                    await cts.CancelAsync();
                }
            }
        }, TestContext.Current.CancellationToken);

        hub.Publish("campaign-1", "first");
        hub.Publish("campaign-1", "second");

        await readTask;

        received.Should().Equal("first", "second");
        hub.HasSubscribers("campaign-1").Should().BeFalse();
    }

    [Fact]
    public async Task Publish_FansOutToMultipleSubscribers_ForSameKey()
    {
        var hub = new ChannelSubscriberHub<Guid, int>();
        var key = Guid.NewGuid();
        using var cts1 = new CancellationTokenSource();
        using var cts2 = new CancellationTokenSource();

        var s1 = hub.SubscribeAsync(key, cts1.Token);
        var s2 = hub.SubscribeAsync(key, cts2.Token);

        var t1 = ReadSingleAsync(s1, cts1);
        var t2 = ReadSingleAsync(s2, cts2);

        hub.Publish(key, 99);

        (await t1).Should().Be(99);
        (await t2).Should().Be(99);
        hub.HasSubscribers(key).Should().BeFalse();
    }

    private static async Task<int> ReadSingleAsync(
        IAsyncEnumerable<int> stream,
        CancellationTokenSource cts)
    {
        await using var enumerator = stream.GetAsyncEnumerator(cts.Token);
        if (await enumerator.MoveNextAsync())
        {
            var value = enumerator.Current;
            await cts.CancelAsync();
            return value;
        }

        return -1;
    }
}
