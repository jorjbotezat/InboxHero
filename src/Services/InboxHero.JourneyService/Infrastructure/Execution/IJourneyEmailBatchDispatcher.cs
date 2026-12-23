namespace InboxHero.JourneyService.Infrastructure.Execution;

public interface IJourneyEmailBatchDispatcher
{
    Task<Guid> QueueEmailBatchAsync(
        JourneyDbContext dbContext,
        Guid tenantId,
        Guid journeyId,
        Guid campaignId,
        IReadOnlyList<JourneyBatchContactItem> recipients,
        CancellationToken cancellationToken = default);
}
