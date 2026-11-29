using Microsoft.AspNetCore.Mvc;

namespace InboxHero.SegmentationService.Features.Segments.Export.Download;

public sealed class DownloadSegmentExportEndpoint : IEndpoint
{
    private const string TenantIdHeader = "X-Tenant-Id";

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/segments/exports/{jobId:guid}/download",
                async (
                    Guid jobId,
                    [FromQuery] Guid? tenantId,
                    [FromQuery] long? expires,
                    [FromQuery] string? sig,
                    HttpContext httpContext,
                    ITenantContext tenantContext,
                    IExportJobCoordinator coordinator,
                    IExportBlobStorage blobStorage,
                    ExportDownloadSigner signer,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(
                        jobId,
                        tenantId,
                        expires,
                        sig,
                        httpContext,
                        tenantContext,
                        coordinator,
                        blobStorage,
                        signer,
                        cancellationToken))
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK, contentType: SegmentCsvExportWorker.CsvContentType)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status410Gone)
            .WithTags(nameof(Segment))
            .WithName(nameof(DownloadSegmentExportEndpoint))
            .WithSummary("Download completed segment CSV export")
            .WithDescription("Streams the generated segment CSV export file via HMAC-signed query parameters or authenticated tenant context.");
    }

    internal static async Task<IResult> HandleAsync(
        Guid jobId,
        Guid? tenantId,
        long? expires,
        string? sig,
        HttpContext httpContext,
        ITenantContext tenantContext,
        IExportJobCoordinator coordinator,
        IExportBlobStorage blobStorage,
        ExportDownloadSigner signer,
        CancellationToken cancellationToken)
    {
        var hasSignedParams = expires.HasValue || !string.IsNullOrWhiteSpace(sig);
        var (authorized, resolvedTenantId, snapshot, errorResult) = hasSignedParams
            ? AuthorizeSignedRequest(jobId, tenantId, expires, sig, coordinator, signer)
            : AuthorizeAuthenticatedRequest(jobId, httpContext, tenantContext, coordinator);

        if (!authorized)
        {
            return errorResult!;
        }

        var statusError = ValidateSnapshotReady(snapshot!);
        if (statusError is not null)
        {
            return statusError;
        }

        var stream = await blobStorage.OpenReadAsync(resolvedTenantId, jobId, snapshot!.FileName!, cancellationToken);
        if (stream is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Stream(
            stream,
            contentType: SegmentCsvExportWorker.CsvContentType,
            fileDownloadName: snapshot.FileName);
    }

    private static (bool Authorized, Guid TenantId, ExportJobSnapshot? Snapshot, IResult? ErrorResult)
        AuthorizeSignedRequest(
            Guid jobId,
            Guid? tenantId,
            long? expires,
            string? sig,
            IExportJobCoordinator coordinator,
            ExportDownloadSigner signer)
    {
        if (!tenantId.HasValue || tenantId.Value == Guid.Empty || !expires.HasValue || string.IsNullOrWhiteSpace(sig))
        {
            return (false, Guid.Empty, null, TypedResults.Unauthorized());
        }

        var snapshot = coordinator.GetSnapshot(tenantId.Value, jobId);
        if (snapshot is null || string.IsNullOrWhiteSpace(snapshot.FileName))
        {
            return (false, Guid.Empty, null, TypedResults.Unauthorized());
        }

        if (!signer.Verify(tenantId.Value, jobId, snapshot.FileName, expires.Value, sig))
        {
            return (false, Guid.Empty, null, TypedResults.Unauthorized());
        }

        return (true, tenantId.Value, snapshot, null);
    }

    private static (bool Authorized, Guid TenantId, ExportJobSnapshot? Snapshot, IResult? ErrorResult)
        AuthorizeAuthenticatedRequest(
            Guid jobId,
            HttpContext httpContext,
            ITenantContext tenantContext,
            IExportJobCoordinator coordinator)
    {
        var resolvedTenantId = ResolveAuthenticatedTenantId(httpContext, tenantContext);
        if (resolvedTenantId == Guid.Empty)
        {
            return (false, Guid.Empty, null, TypedResults.Unauthorized());
        }

        var snapshot = coordinator.GetSnapshot(resolvedTenantId, jobId);
        if (snapshot is null)
        {
            return (false, Guid.Empty, null, TypedResults.NotFound());
        }

        return (true, resolvedTenantId, snapshot, null);
    }

    private static Guid ResolveAuthenticatedTenantId(HttpContext httpContext, ITenantContext tenantContext)
    {
        if (tenantContext.TenantId != Guid.Empty)
        {
            return tenantContext.TenantId;
        }

        if (httpContext.User?.Identity?.IsAuthenticated != true)
        {
            return Guid.Empty;
        }

        if (httpContext.User.IsInRole(InboxHeroRoles.PlatformAdmin))
        {
            return TryParseTenantHeader(httpContext);
        }

        var groupPaths = httpContext.User.FindAll("groups").Select(c => (string?)c.Value).ToArray();
        var tenantIds = TenantGroupRoleParser.ExtractTenantIds(groupPaths);
        if (tenantIds.Count == 0)
        {
            return Guid.Empty;
        }

        var headerTenantId = TryParseTenantHeader(httpContext);
        if (headerTenantId != Guid.Empty)
        {
            return tenantIds.Contains(headerTenantId) ? headerTenantId : Guid.Empty;
        }

        return tenantIds.Count == 1 ? tenantIds[0] : Guid.Empty;
    }

    private static Guid TryParseTenantHeader(HttpContext httpContext)
    {
        return httpContext.Request.Headers.TryGetValue(TenantIdHeader, out var headerValue) &&
               Guid.TryParse(headerValue.ToString(), out var parsed) &&
               parsed != Guid.Empty
            ? parsed
            : Guid.Empty;
    }

    private static IResult? ValidateSnapshotReady(ExportJobSnapshot snapshot)
    {
        if (snapshot.Status == ExportJobStatus.Expired)
        {
            return TypedResults.StatusCode(StatusCodes.Status410Gone);
        }

        if (snapshot.Status != ExportJobStatus.Completed || string.IsNullOrWhiteSpace(snapshot.FileName))
        {
            return TypedResults.Conflict();
        }

        return null;
    }
}
