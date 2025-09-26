namespace InboxHero.SegmentationService.Domain;

public interface ISegmentRepository
{
    Task AddAsync(Segment segment);
    Task DeleteAsync(Segment segment);
    Task<IReadOnlyCollection<Segment>> GetAllByTenantIdAsync(Guid tenantId);
    Task<Segment?> GetByIdAsync(Guid tenantId, Guid segmentId);
    Task UpdateAsync(Segment segment);

    Task<IReadOnlyCollection<Contact>> GetContactsInSegmentAsync(Segment segment);
    Task<ulong> GetContactCountInSegmentAsync(Segment segment);
}
