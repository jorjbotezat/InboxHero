namespace InboxHero.TenantManagementService.Features.Invitations.GetInvitationPreview;

public sealed class GetInvitationPreviewEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/invitations/preview",
            async ([FromQuery] string? token, [FromQuery] string? completionToken, ISender sender, CancellationToken ct) =>
                await HandleAsync(token, completionToken, sender, ct))
            .AllowAnonymous()
            .Produces<InvitationPreviewResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithTags("Invitations")
            .WithName(nameof(GetInvitationPreviewEndpoint))
            .WithSummary("Get invitation preview")
            .WithDescription("Returns invite details and whether the invitee needs to set an initial password.");
    }

    private static async Task<Ok<InvitationPreviewResponse>> HandleAsync(
        string? token,
        string? completionToken,
        ISender sender,
        CancellationToken ct)
    {
        var response = await sender.Send(new GetInvitationPreviewCommand(token, completionToken), ct);
        return TypedResults.Ok(response);
    }
}

public sealed record InvitationPreviewResponse(
    Guid TenantId,
    string TenantName,
    string InviteeEmail,
    string[] Roles,
    DateTime ExpiresAt,
    bool RequiresPasswordSetup);
