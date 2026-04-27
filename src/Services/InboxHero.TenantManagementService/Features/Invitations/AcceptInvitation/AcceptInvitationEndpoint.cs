namespace InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;

public sealed class AcceptInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/invitations/accept",
            async (AcceptInvitationRequest request, ISender sender, HttpContext httpContext, CancellationToken ct) =>
                await HandleAsync(request, sender, httpContext, ct))
            .AllowAnonymous()  // Invitee may or may not be authenticated (new vs existing user)
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithTags("Invitations")
            .WithName(nameof(AcceptInvitationEndpoint))
            .WithSummary("Accept an invitation")
            .WithDescription("Accepts an invitation to join a tenant. New users accept after password setup (unauthenticated) — requires StartHostedPasswordSetup to have been called first. Existing users must accept after Keycloak sign-in (authenticated).");
    }

    private static async Task<Ok> HandleAsync(
        AcceptInvitationRequest request,
        ISender sender,
        HttpContext httpContext,
        CancellationToken ct)
    {
        // Extract userId from JWT if authenticated (existing user flow)
        var authenticatedUserId = httpContext.User.FindFirst("sub")?.Value;

        var command = new AcceptInvitationCommand(request.Token, request.CompletionToken, authenticatedUserId);
        await sender.Send(command, ct);
        return TypedResults.Ok();
    }
}

public sealed record AcceptInvitationRequest(
    string? Token,
    string? CompletionToken
);
