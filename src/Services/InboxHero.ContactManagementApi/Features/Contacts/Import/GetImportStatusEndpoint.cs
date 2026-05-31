namespace InboxHero.ContactManagement.Features.Contacts.Import;

public sealed record ImportJobResponse(
    Guid Id,
    Guid TenantId,
    string FileName,
    ImportJobStatus Status,
    DuplicateStrategy DuplicateStrategy,
    int TotalRows,
    int ProcessedRows,
    int SkippedRows,
    int ErrorCount,
    bool HasErrors,
    DateTime CreatedAt)
{
    public static ImportJobResponse From(ImportJob job) => new(
        job.Id,
        job.TenantId,
        job.FileName,
        job.Status,
        job.DuplicateStrategy,
        job.TotalRows,
        job.ProcessedRows,
        job.SkippedRows,
        job.ErrorCount,
        job.ErrorCount > 0,
        job.CreatedAt);
}

public sealed class GetImportStatusEndpoint(
    ContactManagementDbContext dbContext,
    ITenantContext tenantContext)
    : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/contacts/import/{jobId:guid}", HandleAsync)
           .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
           .Produces<ImportJobResponse>()
           .WithTags("Import")
           .WithName(nameof(GetImportStatusEndpoint));
    }

    private async Task<Results<Ok<ImportJobResponse>, NotFound>> HandleAsync(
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

        return TypedResults.Ok(ImportJobResponse.From(job));
    }
}
