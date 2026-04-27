namespace InboxHero.TenantManagementService.Features.Invitations.StartHostedPasswordSetup;

public sealed class StartHostedPasswordSetupEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/invitations/start-hosted-password-setup",
            async (StartHostedPasswordSetupRequest request, ISender sender, CancellationToken ct) =>
                await HandleAsync(request, sender, ct))
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithTags("Invitations")
            .WithName(nameof(StartHostedPasswordSetupEndpoint))
            .WithSummary("Start hosted password setup")
            .WithDescription("Triggers Keycloak's hosted password setup flow for an invited user.");
    }

    private static async Task<Ok> HandleAsync(
        StartHostedPasswordSetupRequest request,
        ISender sender,
        CancellationToken ct)
    {
        await sender.Send(new StartHostedPasswordSetupCommand(request.Token), ct);
        return TypedResults.Ok();
    }
}

public sealed record StartHostedPasswordSetupRequest(
    [property: Required(ErrorMessage = "Token is required")]
    string Token);
