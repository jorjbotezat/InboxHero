namespace InboxHero.EmailTemplateService.Features.Templates.Create;

public sealed class CreateTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/templates",
                async (CreateTemplateRequest request, ISender sender, LinkGenerator linker, CancellationToken cancellationToken) =>
                    await HandleAsync(request, sender, linker, cancellationToken)
            )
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
        LinkGenerator linker,
        CancellationToken cancellationToken)
    {
        var command = new CreateTemplateCommand(
            request.TenantId,
            request.Name,
            request.Subject,
            request.Description,
            request.IsBeeFreeTemplate,
            request.IsDraft);

        var template = await sender.Send(command, cancellationToken);

        var path = linker.GetPathByName(nameof(CreateTemplateEndpoint), new { id = template.Id })
                   ?? $"/templates/{template.Id}";

        return TypedResults.Created(path, new TemplateResponse(template));
    }
}

public sealed record CreateTemplateRequest(
    Guid TenantId,
    string Name,
    string? Subject = null,
    string? Description = null,
    bool IsBeeFreeTemplate = false,
    bool IsDraft = true);

public sealed record TemplateResponse(
    Guid Id,
    Guid TenantId,
    string Name,
    string? Subject,
    string? Description,
    bool IsDraft,
    bool IsDeleted,
    bool HasContent,
    string? BeeFreeJsonBlobPath,
    DateTime CreatedAt,
    DateTime? LastModifiedAt,
    DateTime? PublishedAt)
{
    public TemplateResponse(EmailTemplate template) : this(
        template.Id,
        template.TenantId,
        template.Name,
        template.Subject,
        template.Description,
        template.IsDraft,
        template.IsDeleted,
        false, // Content uploaded separately
        template.BeeFreeJsonBlobPath,
        template.CreatedAt,
        template.LastModifiedAt,
        template.PublishedAt)
    { }
}
