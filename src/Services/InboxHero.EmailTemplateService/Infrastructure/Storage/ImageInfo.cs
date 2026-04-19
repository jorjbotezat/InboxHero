namespace InboxHero.EmailTemplateService.Infrastructure.Storage;

public sealed record ImageInfo(Guid Id, string Url, string FileName, long SizeBytes, DateTimeOffset UploadedAt);
