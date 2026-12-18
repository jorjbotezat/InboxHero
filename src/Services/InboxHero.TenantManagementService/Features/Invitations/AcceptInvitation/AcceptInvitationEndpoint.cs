namespace InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;

public sealed class AcceptInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/invitations/accept",
            async (AcceptInvitationRequest request, HttpContext httpContext, ISender sender, CancellationToken ct) =>
                await HandleAsync(request, httpContext, sender, ct))
            .AllowAnonymous()
            .Produces<AcceptInvitationResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem()
            .WithTags("Invitations")
            .WithName(nameof(AcceptInvitationEndpoint))
            .WithSummary("Accept an invitation")
            .WithDescription("Accepts an invitation to join a tenant using the invitation token or password setup completion token");
    }

    private static async Task<IResult> HandleAsync(
        AcceptInvitationRequest request,
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        string? authenticatedUserId = null;
        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            authenticatedUserId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? httpContext.User.FindFirstValue("sub");
        }

        var command = new AcceptInvitationCommand(
            Token: request.Token,
            CompletionToken: request.CompletionToken,
            AuthenticatedUserId: authenticatedUserId);

        var result = await sender.Send(command, ct);
        return TypedResults.Ok(result);
    }
}

public sealed record AcceptInvitationRequest(
    string? Token,
    string? CompletionToken
);

public sealed record AcceptInvitationResponse(
    Guid TenantId,
    string[] Roles);
