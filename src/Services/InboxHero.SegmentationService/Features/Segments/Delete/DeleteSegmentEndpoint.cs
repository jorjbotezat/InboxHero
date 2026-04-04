using InboxHero.Shared.Auth;
using System.ComponentModel;

namespace InboxHero.SegmentationService.Features.Segments.Delete;

public sealed class DeleteSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete(
                "/segments/{id:guid}",
                async ([Description("The unique identifier of the segment to be deleted.")] Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(id, sender, tenantContext, cancellationToken)
            )
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Segment))
            .WithName(nameof(DeleteSegmentEndpoint))
            .WithSummary("Delete Segment")
            .WithDescription("Delete a segment by ID")
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner);
    }

    private async Task<NoContent> HandleAsync(Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken)
    {
        var command = new DeleteSegmentCommand(tenantContext.TenantId, id);
        await sender.Send(command, cancellationToken);
        return TypedResults.NoContent();
    }
}
