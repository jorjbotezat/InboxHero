namespace InboxHero.EmailTemplateService.Domain;

public sealed record ImageInfo(Guid Id, string Url, string FileName, long SizeBytes, DateTimeOffset UploadedAt);
