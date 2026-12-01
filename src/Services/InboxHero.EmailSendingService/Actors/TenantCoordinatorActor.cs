namespace InboxHero.EmailSendingService.Actors;

public sealed class TenantCoordinatorActor : ReceiveActor
{
    private readonly DependencyResolver _resolver;
    private readonly ILoggingAdapter _log;

    public TenantCoordinatorActor()
    {
        _log = Context.GetLogger();
        _resolver = DependencyResolver.For(Context.System);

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

    // Stop (not Restart) so in-memory counters are not silently reset.
    // TenantCoordinatorActor.Forward() recreates the child on the next incoming message.
    protected override SupervisorStrategy SupervisorStrategy() =>
        new OneForOneStrategy(
            maxNrOfRetries: 3,
            withinTimeRange: TimeSpan.FromMinutes(1),
            decider: Decider.From(_ => Directive.Stop));
}
