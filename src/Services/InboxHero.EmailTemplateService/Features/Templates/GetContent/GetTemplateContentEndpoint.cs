namespace InboxHero.EmailTemplateService.Features.Templates.GetContent;

public sealed class GetTemplateContentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/templates/{templateId:guid}/content",
                async ([Description("The unique identifier of the template.")] Guid templateId, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, cancellationToken)
            )
            .Produces<TemplateContentResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Templates")
            .WithName(nameof(GetTemplateContentEndpoint))
            .WithSummary("Get template content")
            .WithDescription("Retrieve the HTML and BeeFree JSON content from blob storage");
    }

    private async Task<Ok<TemplateContentResponse>> HandleAsync(
        Guid templateId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var query = new GetTemplateContentQuery(Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"), templateId);
        var content = await sender.Send(query, cancellationToken);

        return TypedResults.Ok(content);
    }
}

public sealed record TemplateContentResponse(
    string Html,
    string? BeeFreeJson);
