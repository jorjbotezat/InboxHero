using Akka.Actor;
using Akka.DependencyInjection;
using Akka.Event;
using InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;

namespace InboxHero.ContactManagementApi.Infrastructure.Import.Actors;

public sealed class ImportCoordinatorActor : ReceiveActor
{
    private readonly DependencyResolver _resolver;
    private readonly ILoggingAdapter _log;

    public ImportCoordinatorActor()
    {
        _log = Context.GetLogger();
        _resolver = DependencyResolver.For(Context.System);

        Receive<StartCsvImportJobMessage>(msg => ForwardToJobActor(msg.TenantId, msg.JobId, msg));
    }

    private void ForwardToJobActor(Guid tenantId, Guid jobId, object message)
    {
        var name = $"import-job-{tenantId:N}-{jobId:N}";
        var child = Context.Child(name);

        if (child.IsNobody())
        {
            _log.Debug("Spawning CsvImportJobActor {ActorName}", name);
            child = Context.ActorOf(_resolver.Props<CsvImportJobActor>(), name);
        }

        child.Forward(message);
    }

    protected override SupervisorStrategy SupervisorStrategy() =>
        new OneForOneStrategy(
            maxNrOfRetries: 3,
            withinTimeRange: TimeSpan.FromMinutes(1),
            decider: Decider.From(_ => Directive.Stop));
}
