using Akka.Actor;
using Akka.DependencyInjection;
using Akka.Event;

using InboxHero.EmailSendingService.Actors.Messages;

namespace InboxHero.EmailSendingService.Actors;

public sealed class TenantCoordinatorActor : ReceiveActor
{
    private readonly IDependencyResolver _resolver;
    private readonly ILoggingAdapter _log;

    public TenantCoordinatorActor(IDependencyResolver resolver)
    {
        _log = Context.GetLogger();
        _resolver = resolver;

        Receive<StartCampaignProcessing>(msg => Forward(msg.CampaignId, msg));
        Receive<PauseCampaignProcessing>(msg => Forward(msg.CampaignId, msg));
        Receive<ResumeCampaignProcessing>(msg => Forward(msg.CampaignId, msg));
        Receive<CancelCampaignProcessing>(msg => Forward(msg.CampaignId, msg));
    }

    private void Forward(Guid campaignId, object message)
    {
        var name = campaignId.ToString("N");
        var child = Context.Child(name);

        if (child.IsNobody())
        {
            _log.Debug("Creating CampaignCoordinatorActor for campaign {CampaignId}", campaignId);
            child = Context.ActorOf(_resolver.Props<CampaignCoordinatorActor>(), name);
        }

        child.Forward(message);
    }

    protected override SupervisorStrategy SupervisorStrategy() =>
        new OneForOneStrategy(
            maxNrOfRetries: 3,
            withinTimeRange: TimeSpan.FromMinutes(1),
            decider: Decider.From(_ => Directive.Restart));
}
