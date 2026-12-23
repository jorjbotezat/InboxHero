namespace InboxHero.CampaignService.Features.Campaigns.Create;

public sealed record CreateCampaignCommand(
    Guid TenantId,
    string Name,
    Guid TemplateId,
    Guid? SegmentId,
    string FromName,
    string FromEmail,
    string Subject,
    CampaignKind Kind = CampaignKind.Broadcast,
    Guid? JourneyId = null) : IRequest<Campaign>;

public sealed class CreateCampaignCommandHandler(
    CampaignDbContext dbContext,
    ILogger<CreateCampaignCommandHandler> logger) : IRequestHandler<CreateCampaignCommand, Campaign>
{
    public async Task<Campaign> Handle(CreateCampaignCommand request, CancellationToken cancellationToken)
    {
        var campaign = request.Kind == CampaignKind.JourneyStep
            ? Campaign.CreateJourneyStep(
                tenantId: request.TenantId,
                name: request.Name,
                templateId: request.TemplateId,
                fromName: request.FromName,
                fromEmail: request.FromEmail,
                subject: request.Subject,
                journeyId: request.JourneyId)
            : new Campaign(
                tenantId: request.TenantId,
                name: request.Name,
                templateId: request.TemplateId,
                segmentId: request.SegmentId ?? throw new BadRequestException("SegmentId is required for broadcast campaigns."),
                fromName: request.FromName,
                fromEmail: request.FromEmail,
                subject: request.Subject);

        await dbContext.Campaigns.AddAsync(campaign, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Campaign created. CampaignId={CampaignId}, TenantId={TenantId}, Kind={Kind}",
            campaign.Id, campaign.TenantId, campaign.Kind);

        return campaign;
    }
}
