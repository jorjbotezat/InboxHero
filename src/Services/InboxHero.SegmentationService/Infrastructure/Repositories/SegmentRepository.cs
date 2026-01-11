namespace InboxHero.SegmentationService.Infrastructure.Repositories;

public sealed class SegmentRepository(
    SegmentationServiceDbContext dbContext,
    ElasticsearchClient elasticsearchClient,
    ElasticQueryFactory elasticQueryFactory) : ISegmentRepository
{
    private readonly SegmentationServiceDbContext _dbContext = dbContext;
    private readonly ElasticsearchClient _elasticsearchClient = elasticsearchClient;
    private readonly ElasticQueryFactory _elasticQueryFactory = elasticQueryFactory;

    public async Task<Segment?> GetByIdAsync(Guid tenantId, Guid segmentId, CancellationToken cancellationToken = default) =>
        await _dbContext.Segments.FindAsync([segmentId, tenantId], cancellationToken);

    public async Task<IReadOnlyCollection<Segment>> GetAllByTenantIdAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        await _dbContext.Segments
            .Where(s => s.TenantId == tenantId)
            .ToListAsync(cancellationToken);

    public async Task<PaginatedResult<Segment>> GetPagedByTenantIdAsync(Guid tenantId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 50;
        if (pageSize > 500) pageSize = 500;

        var query = _dbContext.Segments.Where(s => s.TenantId == tenantId);

        var total = await query.LongCountAsync(cancellationToken);
        if (total == 0)
        {
            return PaginatedResult<Segment>.Empty(page, pageSize);
        }

        var skip = (page - 1) * pageSize;
        if (skip >= total)
        {
            return PaginatedResult<Segment>.Empty(page, pageSize);
        }

        var items = await query
            .OrderBy(s => s.CreatedAt)  // deterministic ordering
            .ThenBy(s => s.Id)
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return PaginatedResult<Segment>.Create(items, page, pageSize, total);
    }

    public async Task AddAsync(Segment segment, CancellationToken cancellationToken = default)
    {
        await _dbContext.Segments.AddAsync(segment, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Segment segment, CancellationToken cancellationToken = default)
    {
        _dbContext.Segments.Update(segment);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Segment segment, CancellationToken cancellationToken = default)
    {
        _dbContext.Segments.Remove(segment);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<ContactSearchDocument>> GetContactsInSegmentAsync(Segment segment, CancellationToken cancellationToken = default)
    {
        var criteriaQuery = _elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);

        var response = await _elasticsearchClient.SearchAsync<ContactSearchDocument>(s => s
            .Indices("contacts")
            .Query(criteriaQuery), cancellationToken);

        return response.Documents;
    }

    public async Task<PaginatedResult<ContactSearchDocument>> GetContactsInSegmentAsync(Segment segment, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 50;
        if (pageSize > 500) pageSize = 500;

        var criteriaQuery = _elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);
        var from = (page - 1) * pageSize;

        var response = await _elasticsearchClient.SearchAsync<ContactSearchDocument>(s => s
            .Indices("contacts")
            .From(from)
            .Size(pageSize)
            .TrackTotalHits(true)
            .Query(criteriaQuery),
            cancellationToken);

        var total = response.HitsMetadata?.Total?.Value1?.Value ?? 0;
        return PaginatedResult<ContactSearchDocument>.Create(response.Documents, page, pageSize, total);
    }

    public async Task<long> GetContactCountInSegmentAsync(Segment segment, CancellationToken cancellationToken = default)
    {
        var criteriaQuery = _elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);

        var countResponse = await _elasticsearchClient.CountAsync<ContactSearchDocument>(c => c
            .Indices("contacts")
            .Query(criteriaQuery), cancellationToken);

        return countResponse.Count;
    }
}
