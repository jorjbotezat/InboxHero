namespace InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;

public sealed class CreateInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/tenants/{tenantId:guid}/invitations",
            async (Guid tenantId, CreateInvitationRequest request, ISender sender, ITenantContext tenantContext, IOptions<TenantManagementOptions> serviceOptions, CancellationToken ct) =>
                await HandleAsync(tenantId, request, sender, tenantContext, serviceOptions, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces<CreateInvitationResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesValidationProblem()
            .WithTags("Invitations")
            .WithName(nameof(CreateInvitationEndpoint))
            .WithSummary("Create a new invitation")
            .WithDescription("Creates a new invitation for a user to join a tenant with specified roles");
    }

    private static async Task<IResult> HandleAsync(
        Guid tenantId,
        CreateInvitationRequest request,
        ISender sender,
        ITenantContext tenantContext,
        IOptions<TenantManagementOptions> serviceOptions,
        CancellationToken ct)
    {
        // Validate route tenantId matches active tenant context
        if (tenantId != tenantContext.TenantId)
        {
            return TypedResults.Forbid();
        }

        var command = new CreateInvitationCommand(
            TenantId: tenantId,
            InviteeEmail: request.InviteeEmail,
            Roles: request.Roles);

        var (invitation, rawToken) = await sender.Send(command, ct);

        // Map domain object to response DTO
        var frontendBaseUrl = serviceOptions.Value.FrontendBaseUrl;
        var invitationUrl = $"{frontendBaseUrl}/auth/accept-invitation?token={rawToken}";

        var response = new CreateInvitationResponse(
            InvitationId: invitation.Id,
            InviteeEmail: invitation.InviteeEmail,
            ExpiresAt: invitation.ExpiresAt,
            InvitationUrl: invitationUrl);

        return TypedResults.Created((string?)null, response);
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
    Guid InvitationId,
    string InviteeEmail,
    DateTime ExpiresAt,
    string InvitationUrl);
