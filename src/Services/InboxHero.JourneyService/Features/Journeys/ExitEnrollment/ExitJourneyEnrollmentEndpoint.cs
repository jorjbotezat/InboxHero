namespace InboxHero.JourneyService.Features.Journeys.ExitEnrollment;

public sealed class ExitJourneyEnrollmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/journeys/{id:guid}/enrollments/{enrollmentId:guid}/exit", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(ExitJourneyEnrollmentEndpoint))
            .WithSummary("Manually remove an active contact enrollment from a journey");

    private static async Task<NoContent> HandleAsync(
        Guid id,
        Guid enrollmentId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        await sender.Send(new ExitJourneyEnrollmentCommand(tenantContext.TenantId, id, enrollmentId), cancellationToken);
        return TypedResults.NoContent();
    }
}
