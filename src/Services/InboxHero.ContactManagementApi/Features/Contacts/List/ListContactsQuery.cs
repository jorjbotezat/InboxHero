using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.Core.Search;
using InboxHero.ContactManagement.Domain.ContactAggregate;
using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Kernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InboxHero.ContactManagementApi.Features.Contacts.List;

public sealed record ListContactsQuery(Guid TenantId, int Page, int PageSize)
    : IRequest<PaginatedResult<Contact>>;

public sealed class ListContactsQueryHandler(
    ElasticsearchClient elasticsearchClient,
    ContactManagementDbContext dbContext,
    ILogger<ListContactsQueryHandler> logger)
    : IRequestHandler<ListContactsQuery, PaginatedResult<Contact>>
{
    public async Task<PaginatedResult<Contact>> Handle(ListContactsQuery request, CancellationToken cancellationToken)
    {
        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize < 1 ? 10 : Math.Min(request.PageSize, 100);
        var from = (page - 1) * pageSize;

        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(request.TenantId);

        try
        {
            var response = await elasticsearchClient.SearchAsync<ContactSearchDocument>(s => s
                .Indices(tenantIndex)
                .From(from)
                .Size(pageSize)
                .TrackTotalHits(true)
                .Sort(so => so.Field(f => f.CreatedAt, d => d.Order(SortOrder.Desc))),
                cancellationToken);

            if (response.ApiCallDetails.HttpStatusCode == 404)
            {
                return PaginatedResult<Contact>.Empty(page, pageSize);
            }

            if (response.IsValidResponse)
            {
                long total = 0;
                if (response.HitsMetadata?.Total is not null)
                {
                    total = response.HitsMetadata.Total.Value1 is not null
                        ? response.HitsMetadata.Total.Value1.Value
                        : response.HitsMetadata.Total.Value2;
                }

                if (total == 0 || response.Documents.Count == 0)
                {
                    return PaginatedResult<Contact>.Empty(page, pageSize);
                }

                var items = response.Documents.Select(Contact.FromSearchDocument).ToList();
                return PaginatedResult<Contact>.Create(items, page, pageSize, total);
            }

            logger.LogWarning(
                "Elasticsearch contact search returned invalid response: {DebugInfo}. Falling back to Cosmos DB.",
                response.DebugInformation);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Elasticsearch contact search threw an exception. Falling back to Cosmos DB.");
        }

        return await FallbackToCosmosDbAsync(request, page, pageSize, cancellationToken);
    }

    private async Task<PaginatedResult<Contact>> FallbackToCosmosDbAsync(
        ListContactsQuery request,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Contacts
            .AsNoTracking();

        if (dbContext.Database.IsCosmos())
        {
            query = query.WithPartitionKey(request.TenantId.ToString());
        }

        query = query.Where(c => c.TenantId == request.TenantId);

        var total = await query.LongCountAsync(cancellationToken);

        if (total == 0)
        {
            return PaginatedResult<Contact>.Empty(page, pageSize);
        }

        var skip = (page - 1) * pageSize;

        if (skip >= total)
        {
            return PaginatedResult<Contact>.Empty(page, pageSize);
        }

        var items = await query
            .OrderByDescending(c => c.CreatedAt)
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return PaginatedResult<Contact>.Create(items, page, pageSize, total);
    }
}
