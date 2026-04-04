using InboxHero.Shared.Auth;

namespace InboxHero.EmailTemplateService.Features.Templates.Create;

public sealed class CreateTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/templates",
                async (CreateTemplateRequest request, ISender sender, ITenantContext tenantContext, LinkGenerator linker, CancellationToken cancellationToken) =>
                    await HandleAsync(request, sender, tenantContext, linker, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresTemplateDesigner)
            .Produces<TemplateResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .WithTags("Templates")
            .WithName(nameof(CreateTemplateEndpoint))
            .WithSummary("Create a new email template")
            .WithDescription("Creates a new email template with metadata only. Upload content separately using PUT /templates/{id}/content");
    }

    private async Task<Created<TemplateResponse>> HandleAsync(
        CreateTemplateRequest request,
        ISender sender,
        ITenantContext tenantContext,
        LinkGenerator linker,
        CancellationToken cancellationToken)
    {
        var command = new CreateTemplateCommand(
            tenantContext.TenantId,
            request.Name,
            request.Subject,
            request.Description,
            request.IsVisualTemplate,
            request.IsDraft);

        var template = await sender.Send(command, cancellationToken);

        var path = linker.GetPathByName(nameof(CreateTemplateEndpoint), new { id = template.Id })
                   ?? $"/templates/{template.Id}";

        return TypedResults.Created(path, new TemplateResponse(template));
    }
}

public sealed record CreateTemplateRequest(
    [Required(ErrorMessage = "Template name is required")]
    [MinLength(1, ErrorMessage = "Template name cannot be empty")]
    [MaxLength(200, ErrorMessage = "Template name cannot exceed 200 characters")]
    string Name,
    [MaxLength(500, ErrorMessage = "Subject cannot exceed 500 characters")]
    string? Subject = null,
    [MaxLength(1000, ErrorMessage = "Description cannot exceed 1000 characters")]
    string? Description = null,
    bool IsVisualTemplate = false,
    bool IsDraft = true);
