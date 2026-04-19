namespace InboxHero.EmailTemplateService.Features.Images.Upload;

public sealed class UploadTemplateImageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/templates/images", 
            async ( IFormFile file, ISender sender, CancellationToken ct) =>
                await Handle(file, sender, ct))
        .RequireAuthorization(InboxHeroPolicies.RequiresTemplateDesigner)
        .DisableAntiforgery()
        .WithTags("Templates")
        .WithName(nameof(UploadTemplateImageEndpoint))
        .WithSummary("Upload a tenant image")
        .WithDescription("Uploads an image to Azure Blob Storage for use in visual email templates");
    }

    private static async Task<IResult> Handle(IFormFile file, ISender sender, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return Results.BadRequest("No file provided.");
        }

        var allowedTypes = new[] { "image/jpeg", "image/png", "image/gif", "image/webp" };
        if (!allowedTypes.Contains(file.ContentType))
        {
            return Results.BadRequest("Invalid file type. Allowed: JPEG, PNG, GIF, WebP");
        }

        const long maxSize = 5 * 1024 * 1024; // 5MB
        if (file.Length > maxSize)
        {
            return Results.Problem("File too large. Maximum size: 5MB", statusCode: 413);
        }

        // Buffer the upload so we can inspect magic bytes without consuming the stream.
        // The size is already checked above, so this allocation is bounded to ≤5 MB.
        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        // Validate actual file content against the claimed MIME type.
        // This prevents an attacker from bypassing the Content-Type check by spoofing
        // the header while uploading a non-image payload (e.g. an HTML or script file).
        var header = new byte[12];
        var bytesRead = await buffer.ReadAsync(header.AsMemory(0, 12), ct);
        if (!IsValidImageMagicBytes(header.AsSpan(0, bytesRead), file.ContentType))
        {
            return Results.BadRequest("File content does not match the declared content type.");
        }

        buffer.Position = 0;
        var command = new UploadTemplateImageCommand(buffer, file.FileName, file.ContentType, file.Length);
        var result = await sender.Send(command, ct);

        var response = new ImageInfoResponse(result.Id, result.Url, result.FileName, result.SizeBytes, result.UploadedAt);
        return Results.Ok(response);
    }

    /// <summary>
    /// Validates leading bytes of the upload against known image magic-byte signatures.
    /// </summary>
    /// <remarks>
    /// Checked signatures:
    ///   JPEG  — FF D8 FF
    ///   PNG   — 89 50 4E 47 0D 0A 1A 0A
    ///   GIF   — 47 49 46 38 (37|39) 61  (GIF87a / GIF89a)
    ///   WebP  — 52 49 46 46 xx xx xx xx 57 45 42 50  (RIFF????WEBP)
    /// </remarks>
    private static bool IsValidImageMagicBytes(ReadOnlySpan<byte> header, string mimeType) =>
        mimeType switch
        {
            "image/jpeg" => header.Length >= 3
                         && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,

            "image/png" => header.Length >= 8
                        && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                        && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,

            "image/gif" => header.Length >= 6
                        && header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38
                        && (header[4] == 0x37 || header[4] == 0x39) && header[5] == 0x61,

            "image/webp" => header.Length >= 12
                         && header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46
                         && header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50,

            _ => false
        };
}
