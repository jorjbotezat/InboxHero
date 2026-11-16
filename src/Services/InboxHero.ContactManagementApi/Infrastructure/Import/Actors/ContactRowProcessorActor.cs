using Akka.Actor;
using Akka.Event;
using InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;

namespace InboxHero.ContactManagementApi.Infrastructure.Import.Actors;

public sealed class ContactRowProcessorActor : ReceiveActor
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILoggingAdapter _log;

    public ContactRowProcessorActor(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
        _log = Context.GetLogger();

        ReceiveAsync<ProcessStagedRowMessage>(HandleAsync);
    }

    private async Task HandleAsync(ProcessStagedRowMessage msg)
    {
        var sender = Sender;
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var processor = scope.ServiceProvider.GetRequiredService<ICsvImportRowProcessor>();

            var result = await processor.ProcessRowAsync(
                msg.TenantId,
                msg.Row,
                msg.DuplicateMode,
                msg.Schema);

            sender.Tell(new StagedRowProcessedResult(
                msg.Row.RowNumber,
                msg.Row.RowKey,
                msg.Row.ETag,
                msg.Row.Email.Trim().ToLowerInvariant(),
                result.Outcome,
                result.ErrorMessage));
        }
        catch (Exception ex)
        {
            _log.Error(ex, "Unexpected actor failure processing CSV row {RowNumber} for job {JobId}", msg.Row.RowNumber, msg.JobId);
            sender.Tell(new StagedRowProcessedResult(
                msg.Row.RowNumber,
                msg.Row.RowKey,
                msg.Row.ETag,
                msg.Row.Email.Trim().ToLowerInvariant(),
                RowOutcome.Failed,
                ex.Message));
        }
    }
}
