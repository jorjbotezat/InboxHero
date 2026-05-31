namespace InboxHero.ContactManagement.Features.Contacts.Import;

public sealed class GetImportErrorsEndpoint(
    ContactManagementDbContext dbContext,
    IImportBlobStorage blobStorage,
    ITenantContext tenantContext)
    : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/contacts/import/{jobId:guid}/errors", HandleAsync)
           .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
           .Produces<FileContentHttpResult>(StatusCodes.Status200OK, "text/csv")
           .WithTags("Import")
           .WithName(nameof(GetImportErrorsEndpoint));
    }

    private async Task<Results<FileStreamHttpResult, NotFound, BadRequest<string>>> HandleAsync(
        Guid jobId,
        CancellationToken ct)
    {
        var tenantId = tenantContext.TenantId;
        var job = await dbContext.ImportJobs
            .AsNoTracking()
            .FirstOrDefaultAsync(j => j.Id == jobId && j.TenantId == tenantId, ct);

        if (job is null)
        {
            return TypedResults.NotFound();
        }

        if (string.IsNullOrEmpty(job.ErrorLogBlobPath))
        {
            return TypedResults.BadRequest("No error report available for this job.");
        }

        var stream = await blobStorage.DownloadFileAsync(job.ErrorLogBlobPath, ct);
        return TypedResults.Stream(stream, "text/csv", $"import-errors-{jobId}.csv");
    }
}
