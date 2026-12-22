namespace InboxHero.CampaignService.Features.Campaigns.Create;

public sealed class CreateCampaignEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/campaigns",
            async (CreateCampaignRequest request, ISender sender, ITenantContext tenantContext, LinkGenerator linker, CancellationToken cancellationToken) =>
                await HandleAsync(request, sender, tenantContext, linker, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<CampaignResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithTags("Campaigns")
            .WithName(nameof(CreateCampaignEndpoint))
            .WithSummary("Create a new campaign")
            .WithDescription("Creates a new campaign in draft status");
    }

    private static async Task<Created<CampaignResponse>> HandleAsync(
        CreateCampaignRequest request,
        ISender sender,
        ITenantContext tenantContext,
        LinkGenerator linker,
        CancellationToken cancellationToken)
    {
        var command = new CreateCampaignCommand(
            TenantId: tenantContext.TenantId,
            Name: request.Name,
            TemplateId: request.TemplateId,
            SegmentId: request.SegmentId,
            FromName: request.FromName,
            FromEmail: request.FromEmail,
            Subject: request.Subject,
            Kind: request.Kind,
            JourneyId: request.JourneyId);

        var campaign = await sender.Send(command, cancellationToken);
        var response = new CampaignResponse(campaign);

        var path = linker.GetPathByName("GetCampaignEndpoint", new { id = campaign.Id });

        return TypedResults.Created(path, response);
    }
}

public sealed record CreateCampaignRequest(
    [Required(ErrorMessage = "Name is required")]
    [MaxLength(200, ErrorMessage = "Name cannot exceed 200 characters")]
    string Name,

    [Required(ErrorMessage = "TemplateId is required")]
    Guid TemplateId,

    Guid? SegmentId,

    [Required(ErrorMessage = "FromName is required")]
    [MaxLength(200, ErrorMessage = "FromName cannot exceed 200 characters")]
    string FromName,

    [Required(ErrorMessage = "FromEmail is required")]
    [EmailAddress(ErrorMessage = "FromEmail must be a valid email address")]
    [MaxLength(200, ErrorMessage = "FromEmail cannot exceed 200 characters")]
    string FromEmail,

    [Required(ErrorMessage = "Subject is required")]
    [MaxLength(300, ErrorMessage = "Subject cannot exceed 300 characters")]
    string Subject,

    CampaignKind Kind = CampaignKind.Broadcast,

    Guid? JourneyId = null
);
