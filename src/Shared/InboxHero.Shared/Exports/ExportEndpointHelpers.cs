using System.Runtime.CompilerServices;

namespace InboxHero.Shared.Exports;

/// <summary>
/// Shared SSE streaming helpers for asynchronous export endpoints across microservices.
/// </summary>
public static class ExportEndpointHelpers
{
    public const string ProgressEventType = "export-progress";

    public static async IAsyncEnumerable<ExportJobSnapshot> StreamSnapshotsAsync(
        IExportJobCoordinator coordinator,
        Guid tenantId,
        Guid jobId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var updates = coordinator.SubscribeAsync(tenantId, jobId, cancellationToken);
        await using var enumerator = updates.GetAsyncEnumerator(cancellationToken);

        while (await TryMoveNextAsync(enumerator, cancellationToken))
        {
            yield return enumerator.Current;
        }
    }

    private static async Task<bool> TryMoveNextAsync(
        IAsyncEnumerator<ExportJobSnapshot> enumerator,
        CancellationToken cancellationToken)
    {
        try
        {
            return await enumerator.MoveNextAsync();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
