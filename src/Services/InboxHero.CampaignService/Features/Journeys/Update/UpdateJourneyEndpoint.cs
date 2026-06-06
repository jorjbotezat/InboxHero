namespace InboxHero.CampaignService.Features.Journeys.Update;

public sealed class UpdateJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("/journeys/{id:guid}",
            async (Guid id, UpdateJourneyRequest request, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(id, request, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithTags("Journeys")
            .WithName(nameof(UpdateJourneyEndpoint))
            .WithSummary("Update journey")
            .WithDescription("Updates a draft or paused journey.");
    }

    private static async Task<Ok<JourneyResponse>> HandleAsync(
        Guid id,
        UpdateJourneyRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(
            new UpdateJourneyCommand(
                JourneyId: id,
                TenantId: tenantContext.TenantId,
                Name: request.Name,
                SegmentId: request.SegmentId,
                TemplateId: request.TemplateId,
                FromName: request.FromName,
                FromEmail: request.FromEmail,
                Subject: request.Subject),
            cancellationToken);

        return TypedResults.Ok(JourneyResponse.FromEntity(journey));
    }
}

public sealed record UpdateJourneyRequest(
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
