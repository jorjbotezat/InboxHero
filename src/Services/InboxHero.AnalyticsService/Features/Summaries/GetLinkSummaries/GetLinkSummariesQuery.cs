namespace InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;

public sealed record GetLinkSummariesQuery(Guid CampaignId, Guid TenantId, int Page = 1, int PageSize = 10) : IRequest<List<LinkSummaryDto>>;

public sealed class GetLinkSummariesQueryHandler(
    AnalyticsDbContext db) : IRequestHandler<GetLinkSummariesQuery, List<LinkSummaryDto>>
{
    public async Task<List<LinkSummaryDto>> Handle(GetLinkSummariesQuery request, CancellationToken cancellationToken)
    {
        var offset = (request.Page - 1) * request.PageSize;

        return await db.Database
            .SqlQuery<LinkSummaryDto>($"""
                SELECT s."CampaignId", s."LinkId", l."OriginalUrl", s."TotalClicks", s."UniqueClicks"
                FROM "mv_campaign_link_summaries" s
                JOIN "CampaignLinks" l ON l."Id" = s."LinkId" AND l."TenantId" = {request.TenantId}
                WHERE s."CampaignId" = {request.CampaignId}
                ORDER BY s."TotalClicks" DESC
                LIMIT {request.PageSize} OFFSET {offset}
                """)
            .ToListAsync(cancellationToken);
    }
}
