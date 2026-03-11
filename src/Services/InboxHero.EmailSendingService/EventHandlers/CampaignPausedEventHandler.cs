using Akka.Hosting;

namespace InboxHero.EmailSendingService.EventHandlers;

public sealed class CampaignPausedEventHandler(IRequiredActor<TenantCoordinatorActor> actor)
    : IRequestHandler<CampaignPausedDomainEvent>
{
    public Task Handle(CampaignPausedDomainEvent notification, CancellationToken ct)
    {
        actor.ActorRef.Tell(new PauseCampaignProcessing(notification.Id, notification.TenantId));
        return Task.CompletedTask;
    }
}
