using System.Runtime.CompilerServices;

namespace InboxHero.AnalyticsService.Features.Exports.StreamExport;

public sealed class StreamCampaignExportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/exports/{jobId:guid}/stream",
            (
                Guid jobId,
                IExportJobCoordinator coordinator,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                Handle(jobId, coordinator, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics Exports")
            .WithName(nameof(StreamCampaignExportEndpoint))
            .WithSummary("Stream campaign export job progress")
            .WithDescription("Server-Sent Events endpoint streaming ExportJobSnapshot progress updates until the export completes or fails.");
    }

    internal static IResult Handle(
        Guid jobId,
        IExportJobCoordinator coordinator,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        return TypedResults.ServerSentEvents(
            StreamAsync(jobId, coordinator, tenantContext.TenantId, cancellationToken),
            eventType: "export-progress");
    }

    private static async IAsyncEnumerable<ExportJobSnapshot> StreamAsync(
        Guid jobId,
        IExportJobCoordinator coordinator,
        Guid tenantId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var enumerator = coordinator
            .SubscribeAsync(tenantId, jobId, cancellationToken)
            .GetAsyncEnumerator(cancellationToken);

        try
        {
            while (true)
            {
                ExportJobSnapshot snapshot;
                try
                {
                    if (!await enumerator.MoveNextAsync())
                    {
                        break;
                    }

                    snapshot = enumerator.Current;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                yield return snapshot;
            }
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
    }
}
