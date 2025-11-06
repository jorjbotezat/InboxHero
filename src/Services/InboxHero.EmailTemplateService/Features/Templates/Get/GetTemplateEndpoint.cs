using System.ComponentModel;

using InboxHero.EmailTemplateService.Features.Templates.Create;

namespace InboxHero.EmailTemplateService.Features.Templates.Get;

public sealed class GetTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/templates/{templateId:guid}",
                async ([Description("The unique identifier of the template to be retrieved.")] Guid templateId, Guid tenantId, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, tenantId, sender, cancellationToken)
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
        Guid tenantId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var query = new GetTemplateQuery(tenantId, templateId);
        var template = await sender.Send(query, cancellationToken);

        return TypedResults.Ok(new TemplateResponse(template));
    }
}
