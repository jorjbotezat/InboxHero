using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public interface ICsvImportProgressBroadcaster
{
    void Publish(CsvImportProgressResponse progress);

    CsvImportProgressResponse? GetLatest(Guid tenantId, Guid jobId);

    IAsyncEnumerable<CsvImportProgressResponse> SubscribeAsync(
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken);
}
