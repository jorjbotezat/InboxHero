namespace InboxHero.TenantManagementService.Features.Admin.GetAllTenants;

public sealed class GetAllTenantsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/admin/tenants",
            async (ISender sender, CancellationToken ct) => await HandleAsync(sender, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresPlatformAdmin)
            .Produces<IReadOnlyList<TenantSummary>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithTags("Admin")
            .WithName(nameof(GetAllTenantsEndpoint))
            .WithSummary("Get all tenants")
            .WithDescription("Returns all tenants with member counts. Platform admin only.");
    }

    private static async Task<IResult> HandleAsync(ISender sender, CancellationToken ct)
    {
        var query = new GetAllTenantsQuery();
        var tenants = await sender.Send(query, ct);
        return TypedResults.Ok(tenants);
    }
}

public sealed record TenantSummary(Guid TenantId, string Name, int MemberCount);
