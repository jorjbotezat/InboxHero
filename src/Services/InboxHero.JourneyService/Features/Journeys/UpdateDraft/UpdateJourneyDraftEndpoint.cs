namespace InboxHero.JourneyService.Features.Journeys.UpdateDraft;

public sealed class UpdateJourneyDraftEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/journeys/{id:guid}", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(UpdateJourneyDraftEndpoint))
            .WithSummary("Update journey draft definition");

    private static async Task<Ok<JourneyResponse>> HandleAsync(
        Guid id,
        UpdateJourneyDraftRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(
            new UpdateJourneyDraftCommand(
                tenantContext.TenantId,
                id,
                request.Name,
                request.Description,
                request.ReEnrollmentPolicy,
                request.Definition),
            cancellationToken);

        return TypedResults.Ok(JourneyResponse.FromEntity(journey));
    }
}

public sealed record UpdateJourneyDraftRequest(
    [Required(ErrorMessage = "Name is required")]
    [MaxLength(200, ErrorMessage = "Name cannot exceed 200 characters")]
    string Name,

    [MaxLength(1000, ErrorMessage = "Description cannot exceed 1000 characters")]
    string? Description,

    ReEnrollmentPolicy ReEnrollmentPolicy,

    [Required(ErrorMessage = "Definition is required")]
    JourneyGraphDefinition Definition);
