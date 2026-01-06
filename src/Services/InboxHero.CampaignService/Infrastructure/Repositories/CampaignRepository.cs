namespace InboxHero.CampaignService.Infrastructure.Repositories;

public sealed class CampaignRepository(CampaignDbContext context) : ICampaignRepository
{
    private readonly CampaignDbContext _context = context;

    public async Task<Campaign?> GetByIdAsync(Guid id, Guid tenantId, CancellationToken cancellationToken = default)
    {
        return await _context.Campaigns
            .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, cancellationToken);
    }

    public async Task<PaginatedResult<Campaign>> GetPagedAsync(
        Guid tenantId,
        int page,
        int pageSize,
        CampaignStatus? status = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Campaigns.Where(c => c.TenantId == tenantId);

        if (status.HasValue)
            query = query.Where(c => c.Status == status.Value);

        if (fromDate.HasValue)
            query = query.Where(c => c.CreatedAt >= fromDate.Value);

        if (toDate.HasValue)
            query = query.Where(c => c.CreatedAt <= toDate.Value);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(c => c.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PaginatedResult<Campaign>(items, page, pageSize, totalCount);
    }

    public async Task<List<Campaign>> GetScheduledCampaignsAsync(DateTime currentTime, CancellationToken cancellationToken = default)
    {
        return await _context.Campaigns
            .Where(c => c.Status == CampaignStatus.Scheduled && c.ScheduledAt <= currentTime)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(Campaign campaign, CancellationToken cancellationToken = default)
    {
        await _context.Campaigns.AddAsync(campaign, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Campaign campaign, CancellationToken cancellationToken = default)
    {
        _context.Campaigns.Update(campaign);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
