namespace InboxHero.TenantManagementService.Features.Invitations.StartHostedPasswordSetup;

public sealed class StartHostedPasswordSetupEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/invitations/start-hosted-password-setup",
            async (StartHostedPasswordSetupRequest request, ISender sender, CancellationToken ct) =>
                await HandleAsync(request, sender, ct))
            .AllowAnonymous()
            .Produces<StartHostedPasswordSetupResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem()
            .WithTags("Invitations")
            .WithName(nameof(StartHostedPasswordSetupEndpoint))
            .WithSummary("Start hosted password setup")
            .WithDescription("Sends a Keycloak password setup email with a completion callback token to complete acceptance");
    }

    private static async Task<IResult> HandleAsync(
        StartHostedPasswordSetupRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var command = new StartHostedPasswordSetupCommand(request.Token);
        var result = await sender.Send(command, ct);
        return TypedResults.Ok(result);
    }
}

public sealed record StartHostedPasswordSetupRequest(
    [Required(ErrorMessage = "Token is required")]
    string Token);

public sealed record StartHostedPasswordSetupResponse(
    string Message,
    DateTime ExpiresAt);
