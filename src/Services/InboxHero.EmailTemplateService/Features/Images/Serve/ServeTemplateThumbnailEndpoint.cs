namespace InboxHero.EmailTemplateService.Features.Images.Serve;

public sealed class ServeTemplateThumbnailEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/images/{tenantId:guid}/templates/{templateId:guid}/thumbnail",
            async (Guid tenantId, Guid templateId, ITemplateStorageService storage, HttpContext httpContext, CancellationToken ct) =>
                await Handle(tenantId, templateId, storage, httpContext, ct))
        .AllowAnonymous()
        .RequireCors("PublicImages")
        .WithTags("Images")
        .WithName(nameof(ServeTemplateThumbnailEndpoint))
        .WithSummary("Serve a template thumbnail image (public)")
        .WithDescription("Streams a rendered email template preview thumbnail from blob storage.");
    }

    private static async Task<IResult> Handle(
        Guid tenantId,
        Guid templateId,
        ITemplateStorageService storage,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var result = await storage.GetThumbnailStreamAsync(tenantId, templateId, ct);
        if (result is null)
        {
            return Results.NotFound();
        }

        httpContext.Response.Headers.CacheControl = "public, max-age=86400";
        return Results.Stream(result.Stream, result.ContentType, result.FileName);
    }
}
