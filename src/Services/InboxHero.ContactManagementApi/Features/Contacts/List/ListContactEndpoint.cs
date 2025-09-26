namespace InboxHero.ContactManagementApi.Features.Contacts.List;

public sealed class ListContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts",
                async (int? page, int? pageSize, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(page, pageSize, sender, cancellationToken)
            )
            .Produces<PaginatedResult<Contact>>(StatusCodes.Status200OK)
            .WithTags(nameof(Contact))
            .WithName(nameof(ListContactEndpoint))
            .WithSummary("List Contacts (paginated)")
            .WithDescription("List paginated contacts for a tenant");
    }

    private async Task<Ok<PaginatedResult<Contact>>> HandleAsync(
        int? page,
        int? pageSize,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var p = (page is null or < 1) ? 1 : page.Value;
        var ps = (pageSize is null or < 1) ? 50 : Math.Min(pageSize.Value, 500);

        var query = new ListContactsQuery(
            TenantId: Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"),
            Page: p,
            PageSize: ps);

        var result = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(result);
    }
}
