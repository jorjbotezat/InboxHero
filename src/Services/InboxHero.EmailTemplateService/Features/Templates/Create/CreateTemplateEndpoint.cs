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
            Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"),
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
    string Name,
    string? Subject = null,
    string? Description = null,
    bool IsBeeFreeTemplate = false,
    bool IsDraft = true);
