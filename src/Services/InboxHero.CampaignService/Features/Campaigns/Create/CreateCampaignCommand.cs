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
    CampaignDbContext dbContext,
    ILogger<CreateCampaignCommandHandler> logger) : IRequestHandler<CreateCampaignCommand, Campaign>
{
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

        await dbContext.Campaigns.AddAsync(campaign, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Campaign created. CampaignId={CampaignId}, TenantId={TenantId}",
            campaign.Id, campaign.TenantId);

        return campaign;
    }
}
