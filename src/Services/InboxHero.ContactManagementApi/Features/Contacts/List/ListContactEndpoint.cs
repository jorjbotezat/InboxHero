using InboxHero.Shared.Auth;

namespace InboxHero.ContactManagementApi.Features.Contacts.List;

public sealed class ListContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts",
                async ([AsParameters] PaginationRequest pagination, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(pagination, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<PaginatedResult<Contact>>(StatusCodes.Status200OK)
            .WithTags(nameof(Contact))
            .WithName(nameof(ListContactEndpoint))
            .WithSummary("List Contacts (paginated)")
            .WithDescription("List paginated contacts for a tenant");
    }

    private async Task<Ok<PaginatedResult<Contact>>> HandleAsync(
        PaginationRequest pagination,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new ListContactsQuery(
            TenantId: tenantContext.TenantId,
            Page: pagination.Page,
            PageSize: pagination.PageSize);

        var result = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(result);
    }
}
