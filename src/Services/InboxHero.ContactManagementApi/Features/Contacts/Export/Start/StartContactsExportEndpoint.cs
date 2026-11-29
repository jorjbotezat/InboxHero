namespace InboxHero.ContactManagementApi.Features.Contacts.Export.Start;

public sealed class StartContactsExportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/contacts/export/csv",
                async (ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<StartContactsExportResponse>(StatusCodes.Status202Accepted)
            .WithTags(nameof(Contact))
            .WithName(nameof(StartContactsExportEndpoint))
            .WithSummary("Start asynchronous CSV export of tenant contacts")
            .WithDescription("Creates an asynchronous contact CSV export job and returns its job ID for SSE progress streaming.");
    }

    internal static async Task<Accepted<StartContactsExportResponse>> HandleAsync(
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new StartContactsExportCommand(tenantContext.TenantId), cancellationToken);
        return TypedResults.Accepted($"/api/contacts/exports/{result.JobId}/stream", result);
    }
}

public sealed record StartContactsExportResponse(Guid JobId);
