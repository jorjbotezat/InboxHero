using InboxHero.CampaignService.Features.Journeys.Get;

namespace InboxHero.CampaignService.Features.Journeys.Create;

public sealed class CreateJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/journeys",
            async (CreateJourneyRequest request, ISender sender, ITenantContext tenantContext, LinkGenerator linker, CancellationToken cancellationToken) =>
                await HandleAsync(request, sender, tenantContext, linker, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithTags("Journeys")
            .WithName(nameof(CreateJourneyEndpoint))
            .WithSummary("Create journey")
            .WithDescription("Creates an automation journey in draft status.");
    }

    private static async Task<Created<JourneyResponse>> HandleAsync(
        CreateJourneyRequest request,
        ISender sender,
        ITenantContext tenantContext,
        LinkGenerator linker,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(
            new CreateJourneyCommand(
                TenantId: tenantContext.TenantId,
                Name: request.Name,
                SegmentId: request.SegmentId,
                TemplateId: request.TemplateId,
                FromName: request.FromName,
                FromEmail: request.FromEmail,
                Subject: request.Subject),
            cancellationToken);

        var path = linker.GetPathByName(nameof(GetJourneyEndpoint), new { id = journey.Id })
                   ?? $"/api/journeys/{journey.Id}";
        return TypedResults.Created(path, JourneyResponse.FromEntity(journey));
    }
}

public sealed record CreateJourneyRequest(
    [Required(ErrorMessage = "Name is required")]
    [MaxLength(200, ErrorMessage = "Name cannot exceed 200 characters")]
    string Name,
    [Required(ErrorMessage = "SegmentId is required")]
    Guid SegmentId,
    [Required(ErrorMessage = "TemplateId is required")]
    Guid TemplateId,
    [Required(ErrorMessage = "FromName is required")]
    [MaxLength(200, ErrorMessage = "FromName cannot exceed 200 characters")]
    string FromName,
    [Required(ErrorMessage = "FromEmail is required")]
    [EmailAddress(ErrorMessage = "FromEmail must be a valid email address")]
    [MaxLength(200, ErrorMessage = "FromEmail cannot exceed 200 characters")]
    string FromEmail,
    [Required(ErrorMessage = "Subject is required")]
    [MaxLength(300, ErrorMessage = "Subject cannot exceed 300 characters")]
    string Subject);
