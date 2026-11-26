namespace InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;

public sealed record GetLinkSummariesQuery(
    Guid CampaignId,
    Guid TenantId,
    int Page = 1,
    int PageSize = 10,
    bool BypassMaterializedView = false) : IRequest<List<LinkSummaryResponse>>;

public sealed class GetLinkSummariesQueryHandler(
    AnalyticsDbContext db) : IRequestHandler<GetLinkSummariesQuery, List<LinkSummaryResponse>>
{
    public async Task<List<LinkSummaryResponse>> Handle(GetLinkSummariesQuery request, CancellationToken cancellationToken)
    {
        var offset = (request.Page - 1) * request.PageSize;

        if (!db.Database.IsRelational())
        {
            return await QueryNonRelationalAsync(request, offset, cancellationToken);
        }

        return request.BypassMaterializedView
            ? await QueryLiveRelationalAsync(request, offset, cancellationToken)
            : await QueryMaterializedRelationalAsync(request, offset, cancellationToken);
    }

    private async Task<List<LinkSummaryResponse>> QueryLiveRelationalAsync(
        GetLinkSummariesQuery request,
        int offset,
        CancellationToken cancellationToken)
    {
        return await db.Database
            .SqlQuery<LinkSummaryResponse>($"""
                SELECT l."CampaignId",
                       l."Id" AS "LinkId",
                       l."OriginalUrl",
                       COUNT(e."Id") FILTER (WHERE e."EventType" = 'LinkClicked') AS "TotalClicks",
                       COUNT(DISTINCT e."ContactId") FILTER (WHERE e."EventType" = 'LinkClicked') AS "UniqueClicks"
                FROM "CampaignLinks" l
                LEFT JOIN "AnalyticsEvents" e
                    ON e."CampaignId" = l."CampaignId"
                   AND e."LinkId" = l."Id"
                   AND e."EventType" = 'LinkClicked'
                WHERE l."CampaignId" = {request.CampaignId}
                  AND l."TenantId" = {request.TenantId}
                GROUP BY l."CampaignId", l."Id", l."OriginalUrl"
                ORDER BY "TotalClicks" DESC, l."OriginalUrl" ASC
                LIMIT {request.PageSize} OFFSET {offset}
                """)
            .ToListAsync(cancellationToken);
    }

    private async Task<List<LinkSummaryResponse>> QueryMaterializedRelationalAsync(
        GetLinkSummariesQuery request,
        int offset,
        CancellationToken cancellationToken)
    {
        return await db.Database
            .SqlQuery<LinkSummaryResponse>($"""
                SELECT l."CampaignId",
                       l."Id" AS "LinkId",
                       l."OriginalUrl",
                       COALESCE(s."TotalClicks", (
                           SELECT COUNT(*)
                           FROM "AnalyticsEvents" e
                           WHERE e."CampaignId" = l."CampaignId"
                             AND e."LinkId" = l."Id"
                             AND e."EventType" = 'LinkClicked'
                       )) AS "TotalClicks",
                       COALESCE(s."UniqueClicks", (
                           SELECT COUNT(DISTINCT e."ContactId")
                           FROM "AnalyticsEvents" e
                           WHERE e."CampaignId" = l."CampaignId"
                             AND e."LinkId" = l."Id"
                             AND e."EventType" = 'LinkClicked'
                       )) AS "UniqueClicks"
                FROM "CampaignLinks" l
                LEFT JOIN "mv_campaign_link_summaries" s
                    ON s."LinkId" = l."Id" AND s."CampaignId" = l."CampaignId"
                WHERE l."CampaignId" = {request.CampaignId}
                  AND l."TenantId" = {request.TenantId}
                ORDER BY "TotalClicks" DESC, l."OriginalUrl" ASC
                LIMIT {request.PageSize} OFFSET {offset}
                """)
            .ToListAsync(cancellationToken);
    }

    private async Task<List<LinkSummaryResponse>> QueryNonRelationalAsync(
        GetLinkSummariesQuery request,
        int offset,
        CancellationToken cancellationToken)
    {
        var links = await db.CampaignLinks
            .AsNoTracking()
            .Where(l => l.CampaignId == request.CampaignId && l.TenantId == request.TenantId)
            .ToListAsync(cancellationToken);

        var clickEvents = await db.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.CampaignId == request.CampaignId
                        && e.TenantId == request.TenantId
                        && e.EventType == AnalyticsEventType.LinkClicked
                        && e.LinkId != null)
            .Select(e => new { LinkId = e.LinkId!.Value, e.ContactId })
            .ToListAsync(cancellationToken);

        var clicksByLink = clickEvents
            .GroupBy(e => e.LinkId)
            .ToDictionary(
                g => g.Key,
                g => (Total: g.LongCount(), Unique: g.Select(x => x.ContactId).Distinct().LongCount()));

        return BuildLinkSummaries(links, clicksByLink, offset, request.PageSize);
    }

    private static List<LinkSummaryResponse> BuildLinkSummaries(
        List<CampaignLink> links,
        Dictionary<Guid, (long Total, long Unique)> clicksByLink,
        int offset,
        int pageSize)
    {
        return links
            .Select(l =>
            {
                clicksByLink.TryGetValue(l.Id, out var stats);
                return new LinkSummaryResponse(l.CampaignId, l.Id, l.OriginalUrl, stats.Total, stats.Unique);
            })
            .OrderByDescending(l => l.TotalClicks)
            .ThenBy(l => l.OriginalUrl, StringComparer.OrdinalIgnoreCase)
            .Skip(offset)
            .Take(pageSize)
            .ToList();
    }
}
