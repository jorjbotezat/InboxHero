namespace InboxHero.ContactManagementApi.Infrastructure.Export;

/// <summary>
/// Streams tenant contact documents in batches for asynchronous export processing.
/// </summary>
public interface IContactsExportReader
{
    Task<long?> CountContactsAsync(Guid tenantId, CancellationToken cancellationToken = default);

    IAsyncEnumerable<IReadOnlyList<ContactSearchDocument>> StreamContactBatchesAsync(
        Guid tenantId,
        int batchSize = 1000,
        CancellationToken cancellationToken = default);
}
