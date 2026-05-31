namespace InboxHero.ContactManagement.Features.Contacts.Import;

public sealed record StartImportRequest(
    Guid JobId,
    Dictionary<string, string> ColumnMappings,
    DuplicateStrategy DuplicateStrategy);

public sealed class StartImportEndpoint(
    ContactManagementDbContext dbContext,
    IImportJobQueue importJobQueue,
    ITenantContext tenantContext)
    : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/contacts/import/start", HandleAsync)
           .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
           .Produces<ImportJobResponse>(StatusCodes.Status202Accepted)
           .WithTags("Import")
           .WithName(nameof(StartImportEndpoint));
    }

    private async Task<Results<Accepted<ImportJobResponse>, NotFound>> HandleAsync(
        StartImportRequest request,
        CancellationToken ct)
    {
        var tenantId = tenantContext.TenantId;
        var job = await dbContext.ImportJobs
            .FirstOrDefaultAsync(j => j.Id == request.JobId && j.TenantId == tenantId, ct);

        if (job is null)
        {
            return TypedResults.NotFound();
        }

        job.StartProcessing(request.ColumnMappings, request.DuplicateStrategy);
        await dbContext.SaveChangesAsync(ct);

        importJobQueue.Enqueue(job.Id, job.TenantId);

        return TypedResults.Accepted($"/api/contacts/import/{job.Id}", ImportJobResponse.From(job));
    }
}
