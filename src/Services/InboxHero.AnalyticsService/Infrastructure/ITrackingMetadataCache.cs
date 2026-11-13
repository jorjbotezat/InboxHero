using System.ComponentModel;

namespace InboxHero.AnalyticsService.Infrastructure;

[ImmutableObject(true)]
public sealed record CachedLinkInfo(Guid LinkId, Guid CampaignId, Guid TenantId, string OriginalUrl);

public interface ITrackingMetadataCache
{
    ValueTask<Guid> GetCampaignTenantIdAsync(Guid campaignId, CancellationToken ct = default);
    ValueTask<CachedLinkInfo?> GetLinkInfoAsync(Guid linkId, CancellationToken ct = default);
    ValueTask SetCampaignTenantIdAsync(Guid campaignId, Guid tenantId, CancellationToken ct = default);
    ValueTask SetLinkInfoAsync(CachedLinkInfo link, CancellationToken ct = default);
}
