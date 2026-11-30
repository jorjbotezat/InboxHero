namespace InboxHero.ContactManagementApi.EventHandlers;

public sealed class ContactImportJobQueuedEventHandler(
    IRequiredActor<ImportCoordinatorActor> coordinatorActor,
    ILogger<ContactImportJobQueuedEventHandler> logger)
    : IRequestHandler<ContactImportJobQueuedEvent>
{
    public Task Handle(ContactImportJobQueuedEvent request, CancellationToken cancellationToken)
    {
        if (request.TenantId == Guid.Empty || request.JobId == Guid.Empty)
        {
            logger.LogWarning("Ignoring ContactImportJobQueuedEvent with empty TenantId or JobId.");
            return Task.CompletedTask;
        }

        coordinatorActor.ActorRef.Tell(new StartCsvImportJobMessage(request.TenantId, request.JobId));
        return Task.CompletedTask;
    }
}
