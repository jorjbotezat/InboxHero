using InboxHero.Shared.Contracts.Contacts;

namespace InboxHero.SegmentationService.Domain;

public interface ISegmentRepository
{
    Task AddAsync(Segment segment, CancellationToken cancellationToken = default);
    Task UpdateAsync(Segment segment, CancellationToken cancellationToken = default);
    Task DeleteAsync(Segment segment, CancellationToken cancellationToken = default);

    Task<Segment?> GetByIdAsync(Guid tenantId, Guid segmentId, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Segment>> GetAllByTenantIdAsync(Guid tenantId, CancellationToken cancellationToken = default);
    Task<PaginatedResult<Segment>> GetPagedByTenantIdAsync(Guid tenantId, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<ContactSearchDocument>> GetContactsInSegmentAsync(Segment segment, CancellationToken cancellationToken = default);
    Task<PaginatedResult<ContactSearchDocument>> GetContactsInSegmentAsync(Segment segment, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<long> GetContactCountInSegmentAsync(Segment segment, CancellationToken cancellationToken = default);
}
