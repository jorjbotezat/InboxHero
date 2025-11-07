namespace InboxHero.EmailTemplateService.Features.Templates.Get;

public sealed class GetTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/templates/{templateId:guid}",
                async ([Description("The unique identifier of the template to be retrieved.")] Guid templateId, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, cancellationToken)
            )
            .Produces<TemplateResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Templates")
            .WithName(nameof(GetTemplateEndpoint))
            .WithSummary("Get template by ID")
            .WithDescription("Retrieve a template by its ID");
    }

    private async Task<Ok<TemplateResponse>> HandleAsync(
        Guid templateId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var query = new GetTemplateQuery(Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"), templateId);
        var template = await sender.Send(query, cancellationToken);

        return TypedResults.Ok(new TemplateResponse(template));
    }
}
