namespace InboxHero.EmailTemplateService.Features.Templates.GetContent;

public sealed record GetTemplateContentQuery(Guid TenantId, Guid TemplateId) : IRequest<TemplateContentResponse>;

internal sealed class GetTemplateContentQueryHandler : IRequestHandler<GetTemplateContentQuery, TemplateContentResponse>
{
    private readonly EmailTemplateDbContext _dbContext;
    private readonly ITemplateStorageService _storageService;

    public GetTemplateContentQueryHandler(
        EmailTemplateDbContext dbContext,
        ITemplateStorageService storageService)
    {
        _dbContext = dbContext;
        _storageService = storageService;
    }

    public async Task<TemplateContentResponse> Handle(GetTemplateContentQuery request, CancellationToken cancellationToken)
    {
        var template = await _dbContext.EmailTemplates
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken);

        if (template is null)
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");

        var html = await _storageService.GetHtmlAsync(
            template.TenantId,
            template.Id,
            cancellationToken);

        var beeFreeJson = await _storageService.GetBeeFreeJsonAsync(
            template.TenantId,
            template.Id,
            cancellationToken);

        return new TemplateContentResponse(html, beeFreeJson);
    }
}
