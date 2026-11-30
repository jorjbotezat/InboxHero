namespace InboxHero.AnalyticsService.Features.Snapshots.GetCampaignSnapshot;

public sealed record GetCampaignSnapshotQuery(Guid CampaignId, Guid TenantId) : IRequest<CampaignSnapshotResponse?>;

public sealed class GetCampaignSnapshotQueryHandler(
    AnalyticsDbContext db) : IRequestHandler<GetCampaignSnapshotQuery, CampaignSnapshotResponse?>
{
    public async Task<CampaignSnapshotResponse?> Handle(GetCampaignSnapshotQuery request, CancellationToken cancellationToken)
    {
        return await db.CampaignSnapshots
            .AsNoTracking()
            .Where(s => s.CampaignId == request.CampaignId && s.TenantId == request.TenantId)
            .Select(s => new CampaignSnapshotResponse(
                s.CampaignId,
                s.TenantId,
                s.CampaignName,
                s.FromName,
                s.FromEmail,
                s.Subject,
                s.SegmentId,
                s.SegmentName,
                s.TemplateId,
                s.HtmlTemplate,
                s.RecipientCount,
                s.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
