namespace InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;

public sealed class StreamCsvImportProgressEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts/import/{jobId:guid}/stream",
                (
                    Guid jobId,
                    ISender sender,
                    ICsvImportProgressBroadcaster broadcaster,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    Handle(jobId, sender, broadcaster, tenantContext.TenantId, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .WithTags(nameof(Contact))
            .WithName(nameof(StreamCsvImportProgressEndpoint))
            .WithSummary("Stream CSV import job progress in real-time")
            .WithDescription("Server-Sent Events endpoint streaming live CSV import counters and conflict counts.");
    }

    public static bool IsTerminalStatus(string status) =>
        string.Equals(status, Infrastructure.Import.Entities.CsvImportJobStatus.Completed, StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, Infrastructure.Import.Entities.CsvImportJobStatus.Expired, StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, Infrastructure.Import.Entities.CsvImportJobStatus.Failed, StringComparison.OrdinalIgnoreCase);

    private static ServerSentEventsResult<CsvImportProgressResponse> Handle(
        Guid jobId,
        ISender sender,
        ICsvImportProgressBroadcaster broadcaster,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        return TypedResults.ServerSentEvents(
            StreamAsync(jobId, sender, broadcaster, tenantId, cancellationToken),
            eventType: "import-progress");
    }

    private static async IAsyncEnumerable<CsvImportProgressResponse> StreamAsync(
        Guid jobId,
        ISender sender,
        ICsvImportProgressBroadcaster broadcaster,
        Guid tenantId,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Subscribe first so no progress ticks are missed while fetching the initial snapshot.
        var updates = broadcaster.SubscribeAsync(tenantId, jobId, cancellationToken);

        var initial = await TryGetInitialSnapshotAsync(jobId, sender, tenantId, cancellationToken);
        if (initial is not null)
        {
            yield return initial;
            if (IsTerminalStatus(initial.Status))
            {
                yield break;
            }
        }

        await using var enumerator = updates.GetAsyncEnumerator(cancellationToken);
        while (await TryMoveNextAsync(enumerator, cancellationToken))
        {
            yield return enumerator.Current;
            if (IsTerminalStatus(enumerator.Current.Status))
            {
                yield break;
            }
        }
    }

    private static async Task<CsvImportProgressResponse?> TryGetInitialSnapshotAsync(
        Guid jobId,
        ISender sender,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        try
        {
            return await sender.Send(new StreamCsvImportProgressQuery(tenantId, jobId), cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static async Task<bool> TryMoveNextAsync(
        IAsyncEnumerator<CsvImportProgressResponse> enumerator,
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

public sealed record CsvImportProgressResponse(
    Guid JobId,
    Guid TenantId,
    string Status,
    int TotalRows,
    int ProcessedRows,
    int CreatedCount,
    int UpdatedCount,
    int SkippedCount,
    int ConflictCount,
    int FailedCount,
    DateTimeOffset UpdatedAt,
    string? ErrorMessage = null
);
