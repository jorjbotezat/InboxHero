namespace InboxHero.TenantManagementService.Features.Invitations.GetInvitationPreview;

public sealed class GetInvitationPreviewEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/invitations/preview",
            async ([FromQuery] string? token, ISender sender, CancellationToken ct) =>
                await HandleAsync(token, sender, ct))
            .AllowAnonymous()
            .Produces<InvitationPreviewResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithTags("Invitations")
            .WithName(nameof(GetInvitationPreviewEndpoint))
            .WithSummary("Preview invitation details")
            .WithDescription("Retrieves public invitation details for the accept invitation page before authentication");
    }

    private static async Task<IResult> HandleAsync(
        string? token,
        ISender sender,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new BadRequestException("Token is required.");
        }

        var query = new GetInvitationPreviewQuery(token);
        var response = await sender.Send(query, ct);
        return TypedResults.Ok(response);
    }
}

public sealed record InvitationPreviewResponse(
    string TenantName,
    string InviteeEmail,
    string[] Roles,
    DateTime ExpiresAt,
    bool RequiresPasswordSetup);
