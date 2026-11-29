using InboxHero.ContactManagementApi.Infrastructure.Export;
using InboxHero.Shared.Exports;

namespace InboxHero.ContactManagementApi.Features.Contacts.Export.Download;

public sealed class DownloadContactsExportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts/exports/{jobId:guid}/download",
                async (
                    Guid jobId,
                    Guid? tenantId,
                    long? expires,
                    string? sig,
                    IExportJobCoordinator coordinator,
                    IExportBlobStorage blobStorage,
                    ExportDownloadSigner downloadSigner,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(
                        jobId,
                        tenantId,
                        expires,
                        sig,
                        coordinator,
                        blobStorage,
                        downloadSigner,
                        tenantContext,
                        cancellationToken))
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK, contentType: ContactsCsvExportWorker.CsvContentType)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags(nameof(Contact))
            .WithName(nameof(DownloadContactsExportEndpoint))
            .WithSummary("Download a completed contacts CSV export")
            .WithDescription("Streams a completed contacts CSV export using either an HMAC-signed query URL or an authenticated tenant context.");
    }

    internal static async Task<Results<FileStreamHttpResult, NotFound, UnauthorizedHttpResult>> HandleAsync(
        Guid jobId,
        Guid? tenantId,
        long? expires,
        string? sig,
        IExportJobCoordinator coordinator,
        IExportBlobStorage blobStorage,
        ExportDownloadSigner downloadSigner,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var (status, effectiveTenantId, snapshot) = ResolveAuthorizedSnapshot(
            jobId,
            tenantId,
            expires,
            sig,
            coordinator,
            downloadSigner,
            tenantContext);

        if (status == StatusCodes.Status401Unauthorized)
        {
            return TypedResults.Unauthorized();
        }

        if (status == StatusCodes.Status404NotFound || snapshot is null || string.IsNullOrWhiteSpace(snapshot.FileName))
        {
            return TypedResults.NotFound();
        }

        var blobStream = await blobStorage.OpenReadAsync(effectiveTenantId, jobId, snapshot.FileName, cancellationToken);
        if (blobStream is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.File(
            blobStream,
            contentType: ContactsCsvExportWorker.CsvContentType,
            fileDownloadName: snapshot.FileName);
    }

    private static (int StatusCode, Guid TenantId, ExportJobSnapshot? Snapshot) ResolveAuthorizedSnapshot(
        Guid jobId,
        Guid? queryTenantId,
        long? expires,
        string? sig,
        IExportJobCoordinator coordinator,
        ExportDownloadSigner downloadSigner,
        ITenantContext tenantContext)
    {
        var hasSignedParams = queryTenantId.HasValue || expires.HasValue || !string.IsNullOrWhiteSpace(sig);
        if (hasSignedParams)
        {
            return ResolveSignedSnapshot(jobId, queryTenantId, expires, sig, coordinator, downloadSigner);
        }

        if (tenantContext.TenantId == Guid.Empty)
        {
            return (StatusCodes.Status401Unauthorized, Guid.Empty, null);
        }

        var snapshot = coordinator.GetSnapshot(tenantContext.TenantId, jobId);
        return IsDownloadable(snapshot)
            ? (StatusCodes.Status200OK, tenantContext.TenantId, snapshot)
            : (StatusCodes.Status404NotFound, tenantContext.TenantId, null);
    }

    private static (int StatusCode, Guid TenantId, ExportJobSnapshot? Snapshot) ResolveSignedSnapshot(
        Guid jobId,
        Guid? queryTenantId,
        long? expires,
        string? sig,
        IExportJobCoordinator coordinator,
        ExportDownloadSigner downloadSigner)
    {
        if (!queryTenantId.HasValue || queryTenantId.Value == Guid.Empty || !expires.HasValue || string.IsNullOrWhiteSpace(sig))
        {
            return (StatusCodes.Status401Unauthorized, Guid.Empty, null);
        }

        var snapshot = coordinator.GetSnapshot(queryTenantId.Value, jobId);
        if (!IsDownloadable(snapshot))
        {
            return (StatusCodes.Status404NotFound, queryTenantId.Value, null);
        }

        if (!downloadSigner.Verify(queryTenantId.Value, jobId, snapshot!.FileName!, expires.Value, sig))
        {
            return (StatusCodes.Status401Unauthorized, queryTenantId.Value, null);
        }

        return (StatusCodes.Status200OK, queryTenantId.Value, snapshot);
    }

    private static bool IsDownloadable(ExportJobSnapshot? snapshot) =>
        snapshot is not null
        && snapshot.Status == ExportJobStatus.Completed
        && !string.IsNullOrWhiteSpace(snapshot.FileName);
}
