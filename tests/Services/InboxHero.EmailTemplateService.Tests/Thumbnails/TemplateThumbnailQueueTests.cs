namespace InboxHero.EmailTemplateService.Tests.Thumbnails;

public sealed class TemplateThumbnailQueueTests
{
    [Fact]
    public void TryEnqueue_WhenIdsAreEmpty_ShouldReturnFalse()
    {
        var queue = new TemplateThumbnailQueue();

        queue.TryEnqueue(Guid.Empty, Guid.NewGuid()).Should().BeFalse();
        queue.TryEnqueue(Guid.NewGuid(), Guid.Empty).Should().BeFalse();
    }

    [Fact]
    public void TryEnqueue_ShouldDeduplicatePendingItemsUntilMarkCompleted()
    {
        var queue = new TemplateThumbnailQueue();
        var tenantId = Guid.NewGuid();
        var templateId = Guid.NewGuid();

        queue.TryEnqueue(tenantId, templateId).Should().BeTrue();
        queue.TryEnqueue(tenantId, templateId).Should().BeFalse();

        queue.MarkCompleted(tenantId, templateId);

        queue.TryEnqueue(tenantId, templateId).Should().BeTrue();
    }

    [Fact]
    public async Task TryEnqueue_WhenCapacityExceeded_ShouldDropOldestAndClearPendingEntry()
    {
        var queue = new TemplateThumbnailQueue(capacity: 2);
        var tenantId = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();

        queue.TryEnqueue(tenantId, first).Should().BeTrue();
        queue.TryEnqueue(tenantId, second).Should().BeTrue();
        queue.TryEnqueue(tenantId, third).Should().BeTrue();

        // Dropped oldest item should have been removed from pending so it can be re-enqueued
        await using var enumerator = queue
            .DequeueAllAsync(TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);

        var dequeued = new List<Guid>();
        while (dequeued.Count < 2 && await enumerator.MoveNextAsync())
        {
            dequeued.Add(enumerator.Current.TemplateId);
        }

        dequeued.Should().Equal(second, third);
        queue.TryEnqueue(tenantId, first).Should().BeTrue();
    }
}
