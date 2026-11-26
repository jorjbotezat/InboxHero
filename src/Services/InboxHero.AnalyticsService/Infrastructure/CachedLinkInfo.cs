using System.ComponentModel;

namespace InboxHero.AnalyticsService.Infrastructure;

[ImmutableObject(true)]
public sealed record CachedLinkInfo(Guid LinkId, Guid CampaignId, Guid TenantId, string OriginalUrl);
