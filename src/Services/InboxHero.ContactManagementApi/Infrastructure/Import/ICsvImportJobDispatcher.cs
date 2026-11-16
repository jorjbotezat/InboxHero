namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public interface ICsvImportJobDispatcher
{
    Task DispatchStartJobAsync(Guid tenantId, Guid jobId, CancellationToken cancellationToken = default);
}
