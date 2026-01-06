namespace InboxHero.CampaignService.Features.Campaigns.Schedule;

public sealed record ScheduleCampaignCommand(Guid CampaignId, Guid TenantId, DateTime ScheduledAt) : IRequest<Campaign>;

public sealed class ScheduleCampaignCommandHandler(
    ICampaignRepository campaignRepository,
    ILogger<ScheduleCampaignCommandHandler> logger) : IRequestHandler<ScheduleCampaignCommand, Campaign>
{
    private readonly ICampaignRepository _campaignRepository = campaignRepository;
    private readonly ILogger<ScheduleCampaignCommandHandler> _logger = logger;

    public async Task<Campaign> Handle(ScheduleCampaignCommand request, CancellationToken cancellationToken)
    {
        var campaign = await _campaignRepository.GetByIdAsync(request.CampaignId, request.TenantId, cancellationToken);
        
        if (campaign is null)
        {
            _logger.LogWarning("Campaign not found. CampaignId={CampaignId}", request.CampaignId);
            throw new NotFoundException($"Campaign with ID {request.CampaignId} not found.");
        }

        campaign.Schedule(request.ScheduledAt);

        await _campaignRepository.UpdateAsync(campaign, cancellationToken);

        _logger.LogInformation("Campaign scheduled. CampaignId={CampaignId}, ScheduledAt={ScheduledAt}", 
            campaign.Id, request.ScheduledAt);

        return campaign;
    }
}
