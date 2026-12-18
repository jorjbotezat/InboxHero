namespace InboxHero.ApiGateway.Extensions;

/// <summary>
/// Maps the unified HMAC-signed export download endpoint on the API Gateway.
/// </summary>
public static class ExportDownloadEndpointExtensions
{
    public static WebApplication MapExportDownloadEndpoints(this WebApplication app)
    {
        app.MapGet(
                "/api/exports/{area}/{jobId:guid}/download",
                async (
                    string area,
                    Guid jobId,
                    [FromQuery] Guid? tenantId,
                    [FromQuery] string? fileName,
                    [FromQuery] long? expires,
                    [FromQuery] string? sig,
                    IExportBlobStorage blobStorage,
                    ExportDownloadSigner signer,
                    CancellationToken cancellationToken) =>
                    await ExportEndpointHelpers.HandleSignedDownloadAsync(
                        area,
                        jobId,
                        tenantId,
                        fileName,
                        expires,
                        sig,
                        blobStorage,
                        signer,
                        cancellationToken))
            .AllowAnonymous()
            .RequireRateLimiting(GatewayRateLimitingExtensions.PublicDownloadsPolicy)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Exports")
            .WithName("DownloadExport")
            .WithSummary("Download a completed asynchronous export")
            .WithDescription("Streams a completed export file from Azure Blob Storage after verifying the HMAC-SHA256 signed query parameters.");

        return app;
    }
}
