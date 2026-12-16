using Akka.Hosting;

using InboxHero.EmailSendingService.EventHandlers;

namespace InboxHero.EmailSendingService.Tests;

public sealed class CampaignStartedDomainEventHandlerTests : IAsyncLifetime
{
    private readonly ActorSystem _actorSystem = ActorSystem.Create("campaign-started-handler-tests");

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await _actorSystem.Terminate();

    [Fact]
    public async Task Handle_ValidKeysIncludingSegmentedKey_ForwardsStartCampaignProcessing()
    {
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();

        var receivedTcs = new TaskCompletionSource<StartCampaignProcessing>();
        var probeActor = _actorSystem.ActorOf(Props.Create(() => new CaptureActor(receivedTcs)));
        var requiredActor = Substitute.For<IRequiredActor<TenantCoordinatorActor>>();
        requiredActor.ActorRef.Returns(probeActor);

        var handler = new CampaignStartedDomainEventHandler(requiredActor);
        var segmentedKey = $"campaign:segmentation:{tenantId}:{segmentId}";

        var notification = new CampaignStartedDomainEvent(
            Id: campaignId,
            TenantId: tenantId,
            CacheMetadataKey: $"campaign:metadata:{tenantId}:{campaignId}",
            CacheContactsKey: $"campaign:contacts:{tenantId}:{campaignId}",
            CacheContactsPendingKey: $"campaign:contacts:pending:{tenantId}:{campaignId}",
            CacheSegmentedKey: segmentedKey,
            CacheHtmlTemplateKey: $"campaign:htmltemplate:{tenantId}:{campaignId}",
            CacheLinksKey: $"campaign:links:{tenantId}:{campaignId}");

        await handler.Handle(notification, TestContext.Current.CancellationToken);

        var forwarded = await receivedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        forwarded.CampaignId.Should().Be(campaignId);
        forwarded.TenantId.Should().Be(tenantId);
        forwarded.CacheSegmentedKey.Should().Be(segmentedKey);
    }

    [Theory]
    [InlineData("campaign:segmentation:wrong-tenant:11111111-1111-1111-1111-111111111111")]
    [InlineData("campaign:other:00000000-0000-0000-0000-000000000000")]
    [InlineData("campaign:segmentation:not-a-guid")]
    public async Task Handle_InvalidSegmentedKey_ThrowsInvalidOperationException(string badSegmentedKey)
    {
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var requiredActor = Substitute.For<IRequiredActor<TenantCoordinatorActor>>();
        var handler = new CampaignStartedDomainEventHandler(requiredActor);

        var notification = new CampaignStartedDomainEvent(
            Id: campaignId,
            TenantId: tenantId,
            CacheMetadataKey: $"campaign:metadata:{tenantId}:{campaignId}",
            CacheContactsKey: $"campaign:contacts:{tenantId}:{campaignId}",
            CacheContactsPendingKey: $"campaign:contacts:pending:{tenantId}:{campaignId}",
            CacheSegmentedKey: badSegmentedKey,
            CacheHtmlTemplateKey: $"campaign:htmltemplate:{tenantId}:{campaignId}",
            CacheLinksKey: $"campaign:links:{tenantId}:{campaignId}");

        Func<Task> act = () => handler.Handle(notification, TestContext.Current.CancellationToken);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private sealed class CaptureActor : ReceiveActor
    {
        public CaptureActor(TaskCompletionSource<StartCampaignProcessing> tcs)
        {
            Receive<StartCampaignProcessing>(msg => tcs.TrySetResult(msg));
        }
    }
}
