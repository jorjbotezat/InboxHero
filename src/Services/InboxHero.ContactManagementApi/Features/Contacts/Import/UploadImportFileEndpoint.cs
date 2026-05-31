namespace InboxHero.ContactManagement.Features.Contacts.Import;

public sealed record UploadImportFileResponse(Guid JobId, List<string> Headers);

public sealed class UploadImportFileEndpoint(
    ContactManagementDbContext dbContext,
    IImportBlobStorage blobStorage,
    ITenantContext tenantContext)
    : IEndpoint
{
    /// <summary>Maximum allowed CSV upload size (50 MB).</summary>
    private const long MaxFileSizeBytes = 50L * 1024 * 1024;

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/csv",
        "application/csv",
        "application/vnd.ms-excel",
        "text/plain",
    };

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/contacts/import/upload", HandleAsync)
           .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
           .DisableAntiforgery()
           .Produces<UploadImportFileResponse>(StatusCodes.Status201Created)
           .ProducesValidationProblem()
           .WithTags("Import")
           .WithName(nameof(UploadImportFileEndpoint));
    }

    private async Task<Results<Created<UploadImportFileResponse>, ValidationProblem>> HandleAsync(
        IFormFile file,
        CancellationToken ct)
    {
        // --- Security: file size guard -------------------------------------------------
        if (file.Length == 0)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["file"] = ["The uploaded file is empty."]
            });
        }

        if (file.Length > MaxFileSizeBytes)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["file"] = [$"File size exceeds the maximum allowed limit of {MaxFileSizeBytes / 1024 / 1024} MB."]
            });
        }

        // --- Security: MIME type guard -------------------------------------------------
        if (!AllowedContentTypes.Contains(file.ContentType))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["file"] = [$"Invalid content type '{file.ContentType}'. Only CSV files are accepted."]
            });
        }

        // --- Security: extension guard ------------------------------------------------
        var extension = Path.GetExtension(file.FileName);
        if (!string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["file"] = ["Invalid file extension. Only .csv files are accepted."]
            });
        }

        // --- Upload & persist ---------------------------------------------------------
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
