namespace InboxHero.EmailTemplateService.Features.Images.Serve;

public sealed class ServeImageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        // Public endpoint — no auth required. Email clients fetch these URLs directly.
        // TenantId is embedded in the path to avoid relying on JWT-based tenant resolution.
        app.MapGet("/images/{tenantId:guid}/{id:guid}",
            async (Guid tenantId, Guid id, IImageStorageService storage, CancellationToken ct) =>
                await Handle(tenantId, id, storage, ct))
        .AllowAnonymous()
        .RequireCors("PublicImages")
        .WithTags("Images")
        .WithName(nameof(ServeImageEndpoint))
        .WithSummary("Serve a tenant image (public)")
        .WithDescription("Streams an uploaded image from blob storage. Public — no authentication required.");
    }

    private static async Task<IResult> Handle(
        Guid tenantId,
        Guid id,
        IImageStorageService storage,
        CancellationToken ct)
    {
        var result = await storage.GetImageStreamAsync(tenantId, id, ct);
        if (result is null)
        {
            return Results.NotFound();
        }

        return Results.Stream(result.Stream, result.ContentType, result.FileName);
    }
}
