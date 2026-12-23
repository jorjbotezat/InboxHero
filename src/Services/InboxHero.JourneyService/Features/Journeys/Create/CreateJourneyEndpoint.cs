namespace InboxHero.JourneyService.Features.Journeys.Create;

public sealed class CreateJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/journeys", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithTags("Journeys")
            .WithName(nameof(CreateJourneyEndpoint))
            .WithSummary("Create a new journey")
            .WithDescription("Creates a new journey in draft status");

    private static async Task<Created<JourneyResponse>> HandleAsync(
        CreateJourneyRequest request,
        ISender sender,
        ITenantContext tenantContext,
        LinkGenerator linker,
        CancellationToken cancellationToken)
    {
        var command = new CreateJourneyCommand(
            tenantContext.TenantId,
            request.Name,
            request.Description,
            request.ReEnrollmentPolicy,
            request.Definition);

        var journey = await sender.Send(command, cancellationToken);
        var response = JourneyResponse.FromEntity(journey);
        var path = linker.GetPathByName(nameof(GetJourneyEndpoint), new { id = journey.Id });

        return TypedResults.Created(path, response);
    }
}

public sealed record CreateJourneyRequest(
    [Required(ErrorMessage = "Name is required")]
    [MaxLength(200, ErrorMessage = "Name cannot exceed 200 characters")]
    string Name,

    [MaxLength(1000, ErrorMessage = "Description cannot exceed 1000 characters")]
    string? Description = null,

    ReEnrollmentPolicy ReEnrollmentPolicy = ReEnrollmentPolicy.OnceEver,

    JourneyGraphDefinition? Definition = null);
