namespace InboxHero.EmailSendingService.Infrastructure;

public interface IJourneyStepCacheHydrator
{
    Task EnsureHydratedAsync(Guid tenantId, Guid campaignId, CancellationToken ct = default);
}
