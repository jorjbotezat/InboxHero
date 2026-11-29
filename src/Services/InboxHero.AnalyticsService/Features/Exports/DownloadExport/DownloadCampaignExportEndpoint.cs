using InboxHero.AnalyticsService.Infrastructure.Exports;

namespace InboxHero.AnalyticsService.Features.Exports.DownloadExport;

public sealed class DownloadCampaignExportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/exports/{jobId:guid}/download",
            async (
                Guid jobId,
                [FromQuery(Name = "tenantId")] Guid? tenantId,
                [FromQuery(Name = "expires")] long? expires,
                [FromQuery(Name = "sig")] string? sig,
                IExportJobCoordinator coordinator,
                IExportBlobStorage blobStorage,
                ExportDownloadSigner signer,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(
                    jobId, tenantId, expires, sig, coordinator, blobStorage, signer, tenantContext, cancellationToken))
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK, contentType: CampaignExcelWorkbookBuilder.ExcelContentType)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status410Gone)
            .WithTags("Analytics Exports")
            .WithName(nameof(DownloadCampaignExportEndpoint))
            .WithSummary("Download generated campaign Excel export")
            .WithDescription("Streams the generated .xlsx workbook using either an HMAC-signed query string or an authenticated tenant context.");
    }

    internal static async Task<IResult> HandleAsync(
        Guid jobId,
        Guid? queryTenantId,
        long? expires,
        string? signature,
        IExportJobCoordinator coordinator,
        IExportBlobStorage blobStorage,
        ExportDownloadSigner signer,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var hasSignedQuery = queryTenantId.HasValue || expires.HasValue || !string.IsNullOrWhiteSpace(signature);
        if (hasSignedQuery)
        {
            return await HandleSignedDownloadAsync(
                jobId, queryTenantId, expires, signature, coordinator, blobStorage, signer, cancellationToken);
        }

        if (tenantContext.TenantId == Guid.Empty)
        {
            return TypedResults.Unauthorized();
        }

        return await StreamExportFileAsync(tenantContext.TenantId, jobId, coordinator, blobStorage, cancellationToken);
    }

    private static async Task<IResult> HandleSignedDownloadAsync(
        Guid jobId,
        Guid? queryTenantId,
        long? expires,
        string? signature,
        IExportJobCoordinator coordinator,
        IExportBlobStorage blobStorage,
        ExportDownloadSigner signer,
        CancellationToken cancellationToken)
    {
        if (!queryTenantId.HasValue || queryTenantId.Value == Guid.Empty || !expires.HasValue || string.IsNullOrWhiteSpace(signature))
        {
            return TypedResults.Unauthorized();
        }

        var (snapshot, errorResult) = ResolveDownloadableSnapshot(queryTenantId.Value, jobId, coordinator);
        if (errorResult is not null)
        {
            return errorResult;
        }

        if (!signer.Verify(queryTenantId.Value, jobId, snapshot!.FileName!, expires.Value, signature))
        {
            return TypedResults.Unauthorized();
        }

        return await OpenBlobResultAsync(queryTenantId.Value, jobId, snapshot, blobStorage, cancellationToken);
    }

    private static async Task<IResult> StreamExportFileAsync(
        Guid tenantId,
        Guid jobId,
        IExportJobCoordinator coordinator,
        IExportBlobStorage blobStorage,
        CancellationToken cancellationToken)
    {
        var (snapshot, errorResult) = ResolveDownloadableSnapshot(tenantId, jobId, coordinator);
        if (errorResult is not null)
        {
            return errorResult;
        }

        return await OpenBlobResultAsync(tenantId, jobId, snapshot!, blobStorage, cancellationToken);
    }

    private static (ExportJobSnapshot? Snapshot, IResult? ErrorResult) ResolveDownloadableSnapshot(
        Guid tenantId,
        Guid jobId,
        IExportJobCoordinator coordinator)
    {
        var snapshot = coordinator.GetSnapshot(tenantId, jobId);
        if (snapshot is null)
        {
            return (null, TypedResults.NotFound());
        }

        if (snapshot.Status == ExportJobStatus.Expired)
        {
            return (null, TypedResults.StatusCode(StatusCodes.Status410Gone));
        }

        if (snapshot.Status != ExportJobStatus.Completed || string.IsNullOrWhiteSpace(snapshot.FileName))
        {
            return (null, TypedResults.NotFound());
        }

        return (snapshot, null);
    }

    private static async Task<IResult> OpenBlobResultAsync(
        Guid tenantId,
        Guid jobId,
        ExportJobSnapshot snapshot,
        IExportBlobStorage blobStorage,
        CancellationToken cancellationToken)
    {
        var stream = await blobStorage.OpenReadAsync(tenantId, jobId, snapshot.FileName!, cancellationToken);
        if (stream is null)
        {
            return TypedResults.NotFound();
        }

        var contentType = snapshot.ContentType ?? CampaignExcelWorkbookBuilder.ExcelContentType;
        return TypedResults.File(stream, contentType, snapshot.FileName);
    }
}
