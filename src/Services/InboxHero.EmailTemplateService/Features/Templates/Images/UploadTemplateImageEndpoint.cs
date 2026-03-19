namespace InboxHero.EmailTemplateService.Features.Templates.Images;

public sealed class UploadTemplateImageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/templates/images", async (
            IFormFile file,
            ISender sender,
            CancellationToken ct) =>
        {
            if (file is null || file.Length == 0)
                return Results.BadRequest("No file provided.");

            var allowedTypes = new[] { "image/jpeg", "image/png", "image/gif", "image/webp" };
            if (!allowedTypes.Contains(file.ContentType))
                return Results.BadRequest("Invalid file type. Allowed: JPEG, PNG, GIF, WebP");

            const long maxSize = 5 * 1024 * 1024; // 5MB
            if (file.Length > maxSize)
                return Results.Problem("File too large. Maximum size: 5MB", statusCode: 413);

            await using var stream = file.OpenReadStream();
            var command = new UploadTemplateImageCommand(stream, file.FileName, file.ContentType, file.Length);
            var result = await sender.Send(command, ct);

            return Results.Ok(new { result.Url });
        })
        .RequireAuthorization()
        .DisableAntiforgery()
        .WithTags("Templates")
        .WithName(nameof(UploadTemplateImageEndpoint))
        .WithSummary("Upload a tenant image")
        .WithDescription("Uploads an image to Azure Blob Storage for use in visual email templates");
    }
}
