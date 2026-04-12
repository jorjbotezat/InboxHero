namespace InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;

public sealed class AcceptInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/invitations/accept",
            async (AcceptInvitationRequest request, ISender sender, CancellationToken ct) =>
                await HandleAsync(request, sender, ct))
            .AllowAnonymous()  // Invitee is not yet authenticated
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithTags("Invitations")
            .WithName(nameof(AcceptInvitationEndpoint))
            .WithSummary("Accept an invitation")
            .WithDescription("Accepts an invitation to join a tenant using the invitation token");
    }

    private static async Task<Ok> HandleAsync(
        AcceptInvitationRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var command = new AcceptInvitationCommand(request.Token);
        await sender.Send(command, ct);
        return TypedResults.Ok();
    }
}

public sealed record AcceptInvitationRequest(
    [Required(ErrorMessage = "Token is required")]
    string Token
);
