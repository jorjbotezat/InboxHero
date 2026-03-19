namespace InboxHero.EmailTemplateService.Features.Templates.Images;

public sealed record UploadTemplateImageCommand(
    Stream ImageStream,
    string OriginalFileName,
    string ContentType,
    long FileSize) : IRequest<UploadImageResult>;

public sealed record UploadImageResult(string Url);
