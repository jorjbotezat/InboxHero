using Akka.Hosting;

namespace InboxHero.EmailSendingService.EventHandlers;

public sealed class CampaignResumedEventHandler(IRequiredActor<TenantCoordinatorActor> actor)
    : IRequestHandler<CampaignResumedDomainEvent>
{
    public Task Handle(CampaignResumedDomainEvent notification, CancellationToken ct)
    {
        actor.ActorRef.Tell(new ResumeCampaignProcessing(notification.Id, notification.TenantId));
        return Task.CompletedTask;
    }
}
