namespace InboxHero.CampaignService.Features.Campaigns.Get;

public sealed record GetCampaignQuery(Guid CampaignId, Guid TenantId) : IRequest<Campaign>;

public sealed class GetCampaignQueryHandler(
    ICampaignRepository campaignRepository,
    ILogger<GetCampaignQueryHandler> logger) : IRequestHandler<GetCampaignQuery, Campaign>
{
    private readonly ICampaignRepository _campaignRepository = campaignRepository;
    private readonly ILogger<GetCampaignQueryHandler> _logger = logger;

    public async Task<Campaign> Handle(GetCampaignQuery request, CancellationToken cancellationToken)
    {
        var campaign = await _campaignRepository.GetByIdAsync(request.CampaignId, request.TenantId, cancellationToken);
        
        if (campaign is null)
        {
            _logger.LogWarning("Campaign not found. CampaignId={CampaignId}", request.CampaignId);
            throw new NotFoundException($"Campaign with ID {request.CampaignId} not found.");
        }

        return campaign;
    }
}
