using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;

namespace InboxHero.ContactManagementApi.Features.Contacts.Import.GetJob;

public sealed class GetCsvImportJobEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts/import/{jobId:guid}",
                async (Guid jobId, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(jobId, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<CsvImportJobResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Contact))
            .WithName(nameof(GetCsvImportJobEndpoint))
            .WithSummary("Get CSV import job status")
            .WithDescription("Retrieves the current state and counters of a CSV contact import job.");
    }

    private static async Task<Ok<CsvImportJobResponse>> HandleAsync(
        Guid jobId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetCsvImportJobQuery(tenantContext.TenantId, jobId), cancellationToken);
        return TypedResults.Ok(result);
    }
}
