namespace InboxHero.CampaignService.Features.Campaigns.Create;

public sealed record CreateCampaignCommand(
Guid TenantId,
string Name,
Guid TemplateId,
Guid SegmentId,
string FromName,
string FromEmail,
string Subject) : IRequest<Campaign>;

public sealed class CreateCampaignCommandHandler(
    ICampaignRepository campaignRepository,
    ILogger<CreateCampaignCommandHandler> logger) : IRequestHandler<CreateCampaignCommand, Campaign>
{
    private readonly ICampaignRepository _campaignRepository = campaignRepository;
    private readonly ILogger<CreateCampaignCommandHandler> _logger = logger;

    public async Task<Campaign> Handle(CreateCampaignCommand request, CancellationToken cancellationToken)
    {
        var campaign = new Campaign(
            tenantId: request.TenantId,
            name: request.Name,
            templateId: request.TemplateId,
            segmentId: request.SegmentId,
            fromName: request.FromName,
            fromEmail: request.FromEmail,
            subject: request.Subject
        );

        await _campaignRepository.AddAsync(campaign, cancellationToken);

        _logger.LogInformation("Campaign created. CampaignId={CampaignId}, TenantId={TenantId}",
            campaign.Id, campaign.TenantId);

        return campaign;
    }
}
