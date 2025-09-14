
namespace InboxHero.SegmentationService.Infrastructure.Repositories;

public sealed class SegmentRepository(SegmentationServiceDbContext dbContext)
{
    private readonly SegmentationServiceDbContext _dbContext = dbContext;

    public async Task<Segment?> GetByIdAsync(Guid tenantId, Guid segmentId) =>
        await _dbContext.Segments.FindAsync(tenantId, segmentId);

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
}
