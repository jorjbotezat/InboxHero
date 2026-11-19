namespace InboxHero.ContactManagementApi.Features.Contacts.Import.GetConflicts;

public sealed class GetCsvImportConflictsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts/import/{jobId:guid}/conflicts",
                async (
                    Guid jobId,
                    int? page,
                    int? pageSize,
                    ISender sender,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(jobId, page ?? 1, pageSize ?? 50, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<CsvImportConflictsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Contact))
            .WithName(nameof(GetCsvImportConflictsEndpoint))
            .WithSummary("Get CSV import conflicts")
            .WithDescription("Returns paginated duplicate-email conflict rows comparing existing contacts against incoming CSV rows.");
    }

    private static async Task<Ok<CsvImportConflictsResponse>> HandleAsync(
        Guid jobId,
        int page,
        int pageSize,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetCsvImportConflictsQuery(tenantContext.TenantId, jobId, page, pageSize),
            cancellationToken);
        return TypedResults.Ok(result);
    }
}

public sealed record ContactFieldSnapshotItem(
    string Email,
    string? FirstName,
    string? LastName,
    string? PhoneNumber,
    string? Company,
    string? JobTitle,
    IReadOnlyDictionary<string, string> CustomFields
);

public sealed record CsvImportConflictRowItem(
    int RowNumber,
    string Email,
    Guid? ExistingContactId,
    ContactFieldSnapshotItem? ExistingContact,
    ContactFieldSnapshotItem IncomingContact
);

public sealed record CsvImportConflictsResponse(
    Guid JobId,
    int TotalConflicts,
    int Page,
    int PageSize,
    IReadOnlyList<CsvImportConflictRowItem> Conflicts
);
