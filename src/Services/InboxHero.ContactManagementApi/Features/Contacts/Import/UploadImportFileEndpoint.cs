namespace InboxHero.ContactManagement.Features.Contacts.Import;

public sealed record UploadImportFileResponse(Guid JobId, List<string> Headers);

public sealed class UploadImportFileEndpoint(
    ContactManagementDbContext dbContext,
    IImportBlobStorage blobStorage,
    ITenantContext tenantContext)
    : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/contacts/import/upload", HandleAsync)
           .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
           .DisableAntiforgery()
           .Produces<UploadImportFileResponse>(StatusCodes.Status201Created)
           .WithTags("Import")
           .WithName(nameof(UploadImportFileEndpoint));
    }

    private async Task<Created<UploadImportFileResponse>> HandleAsync(
        IFormFile file,
        CancellationToken ct)
    {
        var tenantId = tenantContext.TenantId;
        var blobPath = await blobStorage.UploadFileAsync(tenantId, file.FileName, file.OpenReadStream(), ct);

        var job = new ImportJob(tenantId, file.FileName, blobPath);
        await dbContext.ImportJobs.AddAsync(job, ct);
        await dbContext.SaveChangesAsync(ct);

        var headers = ReadCsvHeaders(await blobStorage.DownloadFileAsync(blobPath, ct));

        return TypedResults.Created($"/api/contacts/import/{job.Id}", new UploadImportFileResponse(job.Id, headers));
    }

    private static List<string> ReadCsvHeaders(Stream stream)
    {
        using var reader = new StreamReader(stream);
        var firstLine = reader.ReadLine() ?? string.Empty;
        return firstLine.Split(',').Select(h => h.Trim('"').Trim()).ToList();
    }
}
