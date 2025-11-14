using System.ComponentModel.DataAnnotations;

namespace InboxHero.EmailTemplateService.Features.Templates.List;

public sealed record ListTemplatesQuery(
    Guid TenantId,
    int Page,
    int PageSize,
    bool DraftsOnly) : IRequest<PaginatedResult<EmailTemplate>>;

internal sealed class ListTemplatesQueryHandler : IRequestHandler<ListTemplatesQuery, PaginatedResult<EmailTemplate>>
{
    private readonly EmailTemplateDbContext _dbContext;

    public ListTemplatesQueryHandler(EmailTemplateDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PaginatedResult<EmailTemplate>> Handle(ListTemplatesQuery request, CancellationToken cancellationToken)
    {
        var query = _dbContext.EmailTemplates
            .Where(t => t.TenantId == request.TenantId && !t.IsDeleted);

        if (request.DraftsOnly)
        {
            query = query.Where(t => t.IsDraft);
        }

        var total = await query.LongCountAsync(cancellationToken);

        if (total == 0)
        {
            return PaginatedResult<EmailTemplate>.Empty(request.Page, request.PageSize);
        }

        var skip = (request.Page - 1) * request.PageSize;
        if (skip >= total)
        {
            return PaginatedResult<EmailTemplate>.Empty(request.Page, request.PageSize);
        }

        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .ThenBy(t => t.Id)
            .Skip(skip)
            .Take(request.PageSize)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return PaginatedResult<EmailTemplate>.Create(items, request.Page, request.PageSize, total);
    }
}
