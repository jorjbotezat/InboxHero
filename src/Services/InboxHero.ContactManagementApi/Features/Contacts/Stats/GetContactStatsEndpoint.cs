using InboxHero.Shared.Auth;

namespace InboxHero.ContactManagement.Features.Contacts.Stats;

public sealed class GetContactStatsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts/stats",
                async (ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<ContactStatsResponse>(StatusCodes.Status200OK)
            .WithTags(nameof(Contact))
            .WithName(nameof(GetContactStatsEndpoint))
            .WithSummary("Get Contact Statistics")
            .WithDescription("Get contact statistics including total count, growth percentage, and last update time.");
    }

    private static async Task<Ok<ContactStatsResponse>> HandleAsync(
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetContactStatsQuery(tenantContext.TenantId), cancellationToken);
        return TypedResults.Ok(result);
    }
}
