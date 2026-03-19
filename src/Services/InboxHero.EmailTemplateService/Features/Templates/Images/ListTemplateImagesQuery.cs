namespace InboxHero.EmailTemplateService.Features.Templates.Images;

public sealed record ListTemplateImagesQuery(int Page, int PageSize) : IRequest<IReadOnlyList<TenantImageResponse>>;

public sealed record TenantImageResponse(Guid Id, string Url, string FileName, long SizeBytes, DateTimeOffset UploadedAt);
