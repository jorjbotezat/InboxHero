namespace InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;

public sealed class CreateInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/tenants/{tenantId:guid}/invitations",
            async (Guid tenantId, CreateInvitationRequest request, ISender sender, ITenantContext tenantContext, CancellationToken ct) =>
                await HandleAsync(tenantId, request, sender, tenantContext, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces<CreateInvitationResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status502BadGateway)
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

        CreateInvitationResponse result;
        try
        {
            result = await sender.Send(command, ct);
        }
        catch (KeycloakShadowUserProvisioningException)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: "Invitation account provisioning failed",
                detail: "The invitation was not created because the account could not be provisioned.");
        }

        return TypedResults.Created((string?)null, result);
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
