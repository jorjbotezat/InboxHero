using InboxHero.AnalyticsService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class TrackingMetadataCache(
    HybridCache hybridCache,
    IServiceScopeFactory scopeFactory) : ITrackingMetadataCache
{
    private static readonly HybridCacheEntryOptions DefaultEntryOptions = new()
    {
        LocalCacheExpiration = TimeSpan.FromMinutes(30),
        Expiration = TimeSpan.FromHours(24)
    };

    public async ValueTask<Guid> GetCampaignTenantIdAsync(Guid campaignId, CancellationToken ct = default)
    {
        var key = $"tracking:campaign:{campaignId:N}:tenant";

        var tenantId = await hybridCache.GetOrCreateAsync(
            key,
            async token =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();
                return await db.CampaignSnapshots
                    .AsNoTracking()
                    .Where(s => s.CampaignId == campaignId)
                    .Select(s => s.TenantId)
                    .FirstOrDefaultAsync(token);
            },
            DefaultEntryOptions,
            cancellationToken: ct);

        // Prevent caching Guid.Empty (negative caching during race condition on campaign creation)
        if (tenantId == Guid.Empty)
        {
            await hybridCache.RemoveAsync(key, ct);
        }

        return tenantId;
    }

    public async ValueTask<CachedLinkInfo?> GetLinkInfoAsync(Guid linkId, CancellationToken ct = default)
    {
        var key = $"tracking:link:{linkId:N}";

        var linkInfo = await hybridCache.GetOrCreateAsync(
            key,
            async token =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();
                var link = await db.CampaignLinks
                    .AsNoTracking()
                    .Where(l => l.Id == linkId)
                    .Select(l => new { l.Id, l.CampaignId, l.TenantId, l.OriginalUrl })
                    .FirstOrDefaultAsync(token);

                return link is not null
                    ? new CachedLinkInfo(link.Id, link.CampaignId, link.TenantId, link.OriginalUrl)
                    : null;
            },
            DefaultEntryOptions,
            cancellationToken: ct);

        if (linkInfo is null)
        {
            await hybridCache.RemoveAsync(key, ct);
        }

        return linkInfo;
    }

    public async ValueTask SetCampaignTenantIdAsync(Guid campaignId, Guid tenantId, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty) return;
        var key = $"tracking:campaign:{campaignId:N}:tenant";
        await hybridCache.SetAsync(key, tenantId, DefaultEntryOptions, cancellationToken: ct);
    }

    public async ValueTask SetLinkInfoAsync(CachedLinkInfo link, CancellationToken ct = default)
    {
        if (link is null || link.LinkId == Guid.Empty) return;
        var key = $"tracking:link:{link.LinkId:N}";
        await hybridCache.SetAsync(key, link, DefaultEntryOptions, cancellationToken: ct);
    }
}
