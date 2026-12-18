namespace InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;

public sealed class CreateInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/invitations",
            async (CreateInvitationRequest request, ISender sender, ITenantContext tenantContext, CancellationToken ct) =>
                await HandleAsync(request, sender, tenantContext, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces<CreateInvitationResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem()
            .WithTags("Invitations")
            .WithName(nameof(CreateInvitationEndpoint))
            .WithSummary("Create a new invitation")
            .WithDescription("Creates a new invitation for a user to join a tenant with specified roles");
    }

    private static async Task<IResult> HandleAsync(
        CreateInvitationRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken ct)
    {
        if (tenantContext.TenantId == Guid.Empty)
        {
            return TypedResults.Forbid();
        }

        var command = new CreateInvitationCommand(
            TenantId: tenantContext.TenantId,
            InviteeEmail: request.InviteeEmail,
            Roles: request.Roles);

        var result = await sender.Send(command, ct);

        return TypedResults.Created($"/api/invitations/{result.Id}", result);
    }
}

public sealed record CreateInvitationRequest(
    [Required(ErrorMessage = "InviteeEmail is required")]
    [EmailAddress(ErrorMessage = "InviteeEmail must be a valid email address")]
    [MaxLength(256, ErrorMessage = "InviteeEmail cannot exceed 256 characters")]
    string InviteeEmail,

    [Required(ErrorMessage = "Roles are required")]
    [MinLength(1, ErrorMessage = "At least one role is required")]
    string[] Roles
);

public sealed record CreateInvitationResponse(
    Guid Id,
    string InviteeEmail,
    DateTime ExpiresAt,
    string InvitationUrl);
