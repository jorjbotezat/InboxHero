namespace InboxHero.EmailTemplateService.Features.Images;

public sealed record ImageInfoResponse(Guid Id, string Url, string FileName, long SizeBytes, DateTimeOffset UploadedAt);
