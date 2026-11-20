using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;

namespace InboxHero.AnalyticsService.Infrastructure.AI;

public sealed class CampaignMetricsSnapshotReader(AnalyticsDbContext db) : ICampaignMetricsSnapshotReader
{
    private const int MaxLinks = 25;

    public async Task<CampaignMetricsInput?> ReadAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken)
    {
        var snapshot = await ReadSnapshotMetadataAsync(tenantId, campaignId, cancellationToken);
        var counts = await ReadAggregatedCountsAsync(tenantId, campaignId, cancellationToken);

        if (snapshot is null && counts is null)
        {
            return null;
        }

        var links = await ReadLinkStatsAsync(tenantId, campaignId, cancellationToken);
        var metrics = ComputeMetrics(
            snapshot?.RecipientCount ?? 0,
            counts ?? CampaignCountRow.Empty,
            links);

        return new CampaignMetricsInput(
            campaignId,
            tenantId,
            snapshot?.CampaignName,
            snapshot?.Subject,
            snapshot?.FromName,
            snapshot?.SegmentName,
            snapshot?.CreatedAt,
            metrics);
    }

    private async Task<SnapshotMetadata?> ReadSnapshotMetadataAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken)
    {
        return await db.CampaignSnapshots
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.CampaignId == campaignId)
            .Select(s => new SnapshotMetadata(
                s.CampaignName,
                s.Subject,
                s.FromName,
                s.SegmentName,
                s.RecipientCount,
                s.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<CampaignCountRow?> ReadAggregatedCountsAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken)
    {
        if (db.Database.IsRelational())
        {
            var mvCounts = await db.Database
                .SqlQuery<CampaignCountRow>($"""
                    SELECT "EmailsSent", "EmailsFailed", "EmailsOpened",
                           "UniqueOpens", "TotalClicks", "UniqueClicks"
                    FROM "mv_campaign_summaries"
                    WHERE "CampaignId" = {campaignId}
                      AND "TenantId"   = {tenantId}
                    """)
                .FirstOrDefaultAsync(cancellationToken);

            if (mvCounts is not null)
            {
                return mvCounts;
            }
        }

        return await ReadLiveCountsAsync(tenantId, campaignId, cancellationToken);
    }

    private async Task<CampaignCountRow?> ReadLiveCountsAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken)
    {
        var baseEvents = db.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.CampaignId == campaignId && e.TenantId == tenantId);

        if (!await baseEvents.AnyAsync(cancellationToken))
        {
            return null;
        }

        var emailsSent = await baseEvents.LongCountAsync(e => e.EventType == AnalyticsEventType.EmailSent, cancellationToken);
        var emailsFailed = await baseEvents.LongCountAsync(e => e.EventType == AnalyticsEventType.EmailFailed, cancellationToken);
        var emailsOpened = await baseEvents.LongCountAsync(e => e.EventType == AnalyticsEventType.EmailOpened, cancellationToken);
        var uniqueOpens = await baseEvents
            .Where(e => e.EventType == AnalyticsEventType.EmailOpened)
            .Select(e => e.ContactId)
            .Distinct()
            .LongCountAsync(cancellationToken);
        var totalClicks = await baseEvents.LongCountAsync(e => e.EventType == AnalyticsEventType.LinkClicked, cancellationToken);
        var uniqueClicks = await baseEvents
            .Where(e => e.EventType == AnalyticsEventType.LinkClicked)
            .Select(e => e.ContactId)
            .Distinct()
            .LongCountAsync(cancellationToken);

        return new CampaignCountRow(emailsSent, emailsFailed, emailsOpened, uniqueOpens, totalClicks, uniqueClicks);
    }

    private async Task<List<LinkStatRow>> ReadLinkStatsAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken)
    {
        if (db.Database.IsRelational())
        {
            return await db.Database
                .SqlQuery<LinkStatRow>($"""
                    SELECT l."Id" AS "LinkId",
                           l."OriginalUrl",
                           COALESCE(m."TotalClicks", 0)  AS "TotalClicks",
                           COALESCE(m."UniqueClicks", 0) AS "UniqueClicks"
                    FROM "CampaignLinks" l
                    LEFT JOIN "mv_campaign_link_summaries" m
                        ON m."CampaignId" = l."CampaignId"
                       AND m."LinkId" = l."Id"
                    WHERE l."CampaignId" = {campaignId}
                      AND l."TenantId"   = {tenantId}
                    ORDER BY "TotalClicks" DESC, "UniqueClicks" DESC, l."Position" ASC
                    LIMIT {MaxLinks}
                    """)
                .ToListAsync(cancellationToken);
        }

        return await ReadLiveLinkStatsAsync(tenantId, campaignId, cancellationToken);
    }

    private async Task<List<LinkStatRow>> ReadLiveLinkStatsAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken)
    {
        var campaignLinks = await db.CampaignLinks
            .AsNoTracking()
            .Where(l => l.CampaignId == campaignId && l.TenantId == tenantId)
            .OrderBy(l => l.Position)
            .ToListAsync(cancellationToken);

        var clickEvents = await db.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.CampaignId == campaignId
                && e.TenantId == tenantId
                && e.EventType == AnalyticsEventType.LinkClicked
                && e.LinkId != null)
            .Select(e => new { LinkId = e.LinkId!.Value, e.ContactId })
            .ToListAsync(cancellationToken);

        var clicksByLink = clickEvents
            .GroupBy(e => e.LinkId)
            .ToDictionary(
                g => g.Key,
                g => (Total: g.LongCount(), Unique: g.Select(x => x.ContactId).Distinct().LongCount()));

        return campaignLinks
            .Select(l =>
            {
                clicksByLink.TryGetValue(l.Id, out var stats);
                return new LinkStatRow(l.Id, l.OriginalUrl, stats.Total, stats.Unique);
            })
            .OrderByDescending(l => l.TotalClicks)
            .ThenByDescending(l => l.UniqueClicks)
            .Take(MaxLinks)
            .ToList();
    }

    internal static ExecutiveSummaryMetricsItem ComputeMetrics(
        int snapshotRecipientCount,
        CampaignCountRow counts,
        IReadOnlyList<LinkStatRow> links)
    {
        var totalRecipients = Math.Max(snapshotRecipientCount, (int)(counts.EmailsSent + counts.EmailsFailed));
        var deliveryRate = ComputePercent(counts.EmailsSent, totalRecipients);
        var bounceFailureRate = ComputePercent(counts.EmailsFailed, totalRecipients);
        var openRate = ComputePercent(counts.UniqueOpens, counts.EmailsSent);
        var ctr = ComputePercent(counts.UniqueClicks, counts.EmailsSent);
        var ctor = ComputePercent(counts.UniqueClicks, counts.UniqueOpens);

        var linkDistribution = links
            .Select(link => new LinkHeatmapDistributionItem(
                link.LinkId,
                link.OriginalUrl,
                link.TotalClicks,
                link.UniqueClicks,
                ComputePercent(link.TotalClicks, counts.TotalClicks),
                ComputePercent(link.UniqueClicks, counts.EmailsSent)))
            .ToList();

        return new ExecutiveSummaryMetricsItem(
            totalRecipients,
            counts.EmailsSent,
            counts.EmailsFailed,
            deliveryRate,
            bounceFailureRate,
            counts.EmailsOpened,
            counts.UniqueOpens,
            openRate,
            counts.TotalClicks,
            counts.UniqueClicks,
            ctr,
            ctor,
            linkDistribution);
    }

    private static double ComputePercent(long numerator, long denominator) =>
        denominator > 0 ? Math.Round(numerator * 100.0 / denominator, 2) : 0d;

    private sealed record SnapshotMetadata(
        string CampaignName,
        string Subject,
        string FromName,
        string SegmentName,
        int RecipientCount,
        DateTimeOffset CreatedAt);

    internal sealed record CampaignCountRow(
        long EmailsSent,
        long EmailsFailed,
        long EmailsOpened,
        long UniqueOpens,
        long TotalClicks,
        long UniqueClicks)
    {
        public static readonly CampaignCountRow Empty = new(0, 0, 0, 0, 0, 0);
    }

    internal sealed record LinkStatRow(
        Guid LinkId,
        string OriginalUrl,
        long TotalClicks,
        long UniqueClicks);
}
