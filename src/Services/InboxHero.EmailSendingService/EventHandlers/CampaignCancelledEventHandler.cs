using Akka.Hosting;

namespace InboxHero.EmailSendingService.EventHandlers;

public sealed class CampaignCancelledEventHandler(IRequiredActor<TenantCoordinatorActor> actor)
    : IRequestHandler<CampaignCancelledDomainEvent>
{
    public Task Handle(CampaignCancelledDomainEvent notification, CancellationToken ct)
    {
        actor.ActorRef.Tell(new CancelCampaignProcessing(notification.Id, notification.TenantId));
        return Task.CompletedTask;
    }
}
