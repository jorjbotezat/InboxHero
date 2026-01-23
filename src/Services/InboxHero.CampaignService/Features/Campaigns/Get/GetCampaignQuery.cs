namespace InboxHero.CampaignService.Features.Campaigns.Get;

public sealed record GetCampaignQuery(Guid CampaignId, Guid TenantId) : IRequest<Campaign>;

public sealed class GetCampaignQueryHandler(
    CampaignDbContext dbContext,
    ILogger<GetCampaignQueryHandler> logger) : IRequestHandler<GetCampaignQuery, Campaign>
{
    public async Task<Campaign> Handle(GetCampaignQuery request, CancellationToken cancellationToken)
    {
        var campaign = await dbContext.Campaigns
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CampaignId && c.TenantId == request.TenantId, cancellationToken);

        if (campaign is null)
        {
            logger.LogWarning("Campaign not found. CampaignId={CampaignId}", request.CampaignId);
            throw new NotFoundException($"Campaign with ID {request.CampaignId} not found.");
        }

        return campaign;
    }
}
