using System.Text.Json.Serialization;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;

namespace InboxHero.ContactManagementApi.Features.Contacts.Import.ResolveConflicts;

public sealed class ResolveCsvImportConflictsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/contacts/import/{jobId:guid}/resolve-conflicts",
                async (
                    Guid jobId,
                    ResolveCsvImportConflictsRequest request,
                    ISender sender,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(jobId, request, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<CsvImportJobResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Contact))
            .WithName(nameof(ResolveCsvImportConflictsEndpoint))
            .WithSummary("Resolve CSV import duplicate conflicts")
            .WithDescription("Applies Skip, Merge, or Replace decisions to staged duplicate contact rows and completes the import job.");
    }

    private static async Task<Ok<CsvImportJobResponse>> HandleAsync(
        Guid jobId,
        ResolveCsvImportConflictsRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new ResolveCsvImportConflictsCommand(
            tenantContext.TenantId,
            jobId,
            request.Decisions ?? [],
            request.ApplyToAllAction);

        var result = await sender.Send(command, cancellationToken);
        return TypedResults.Ok(result);
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<CsvConflictResolutionAction>))]
public enum CsvConflictResolutionAction
{
    Skip,
    Merge,
    Replace
}

public sealed record CsvConflictDecisionItem(
    int RowNumber,
    CsvConflictResolutionAction Action
);

public sealed record ResolveCsvImportConflictsRequest(
    IReadOnlyList<CsvConflictDecisionItem> Decisions,
    CsvConflictResolutionAction? ApplyToAllAction = null
);
