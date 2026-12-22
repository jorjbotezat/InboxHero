namespace InboxHero.EmailSendingService.Actors;

public sealed class JourneyBatchCoordinatorActor : ReceiveActor
{
    private readonly ILoggingAdapter _log = Context.GetLogger();

    public JourneyBatchCoordinatorActor() =>
        Receive<ProcessJourneyEmailBatch>(HandleProcessBatch);

    private void HandleProcessBatch(ProcessJourneyEmailBatch msg)
    {
        var childName = $"journey-batch-{msg.BatchId:N}";
        if (!Context.Child(childName).IsNobody())
        {
            _log.Debug("Journey batch {BatchId} is already being processed", msg.BatchId);
            return;
        }

        var resolver = DependencyResolver.For(Context.System);
        var worker = Context.ActorOf(
            resolver.Props<JourneyBatchWorkerActor>(msg),
            childName);

        _log.Info(
            "Started JourneyBatchWorkerActor for BatchId={BatchId} JourneyId={JourneyId} CampaignId={CampaignId}",
            msg.BatchId, msg.JourneyId, msg.CampaignId);
        worker.Tell(new ProcessNextBatch(msg.CampaignId));
    }
}
