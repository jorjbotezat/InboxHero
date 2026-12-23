namespace InboxHero.JourneyService.Infrastructure.Clients;

public interface IJourneyExternalClients
{
    Task<JourneyStepCacheKeys> ActivateJourneyStepCampaignAsync(
        Guid tenantId, Guid campaignId, CancellationToken cancellationToken = default);

    Task ArchiveJourneyStepCampaignAsync(
        Guid tenantId, Guid campaignId, CancellationToken cancellationToken = default);

    Task<SegmentCriteria?> GetSegmentCriteriaAsync(
        Guid tenantId, Guid segmentId, CancellationToken cancellationToken = default);

    IAsyncEnumerable<ContactSearchDocument> StreamSegmentContactsAsync(
        Guid tenantId, Guid segmentId, CancellationToken cancellationToken = default);

    Task<IReadOnlySet<Guid>> CheckContactsEngagementAsync(
        Guid tenantId,
        Guid campaignId,
        IReadOnlyList<Guid> contactIds,
        EngagementCheckType checkType,
        Guid? linkId = null,
        CancellationToken cancellationToken = default);

    IAsyncEnumerable<Guid> StreamDeliveredCampaignContactsAsync(
        Guid tenantId, Guid campaignId, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, ContactSearchDocument>> GetContactsByIdsAsync(
        Guid tenantId, IReadOnlyList<Guid> contactIds, CancellationToken cancellationToken = default);
}
