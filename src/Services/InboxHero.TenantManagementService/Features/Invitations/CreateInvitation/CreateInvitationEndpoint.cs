using InboxHero.Shared.Auth;
using InboxHero.Shared.Endpoints;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;

public sealed class CreateInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/tenants/{tenantId:guid}/invitations",
            async (Guid tenantId, CreateInvitationRequest request, ISender sender, CancellationToken ct) =>
                await HandleAsync(tenantId, request, sender, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces<InvitationUrlResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithTags("Invitations")
            .WithName(nameof(CreateInvitationEndpoint))
            .WithSummary("Create a new invitation")
            .WithDescription("Creates a new invitation for a user to join a tenant with specified roles");
    }

    private static async Task<Created<InvitationUrlResponse>> HandleAsync(
        Guid tenantId,
        CreateInvitationRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var command = new CreateInvitationCommand(
            TenantId: tenantId,
            InviteeEmail: request.InviteeEmail,
            Roles: request.Roles);

        var invitationUrl = await sender.Send(command, ct);

        return TypedResults.Created(
            invitationUrl,
            new InvitationUrlResponse(invitationUrl));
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

public sealed record InvitationUrlResponse(string InvitationUrl);
