using Elastic.Clients.Elasticsearch;

using SegmentationService.Infrastructure;

namespace InboxHero.SegmentationService.Infrastructure.Repositories;

public sealed class SegmentRepository(
    SegmentationServiceDbContext dbContext,
    ElasticsearchClient elasticsearchClient) : ISegmentRepository
{
    private readonly SegmentationServiceDbContext _dbContext = dbContext;
    private readonly ElasticsearchClient _elasticsearchClient = elasticsearchClient;

    public async Task<Segment?> GetByIdAsync(Guid tenantId, Guid segmentId) =>
        await _dbContext.Segments.FindAsync(segmentId, tenantId);

    public async Task<IReadOnlyCollection<Segment>> GetAllByTenantIdAsync(Guid tenantId) =>
        await _dbContext.Segments
            .Where(s => s.TenantId == tenantId)
            .ToListAsync();

    public async Task AddAsync(Segment segment)
    {
        await _dbContext.Segments.AddAsync(segment);
        await _dbContext.SaveChangesAsync();
    }

    public async Task UpdateAsync(Segment segment)
    {
        _dbContext.Segments.Update(segment);
        await _dbContext.SaveChangesAsync();
    }

    public async Task DeleteAsync(Segment segment)
    {
        _dbContext.Segments.Remove(segment);
        await _dbContext.SaveChangesAsync();
    }

    public async Task<IReadOnlyCollection<Contact>> GetContactsInSegmentAsync(Segment segment)
    {
        var criteriaQuery = ElasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);

        var response = await _elasticsearchClient.SearchAsync<Contact>(s => s
            .Indices("contact")
            .Query(criteriaQuery));

        return response.Documents;
    }

    public async Task<ulong> GetContactCountInSegmentAsync(Segment segment)
    {
        var criteriaQuery = ElasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);

        var countResponse = await _elasticsearchClient.CountAsync<Contact>(c => c
            .Indices("contact")
            .Query(criteriaQuery));

        return (ulong)countResponse.Count;
    }
}
