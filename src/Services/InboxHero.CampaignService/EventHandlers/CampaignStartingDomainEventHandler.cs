using InboxHero.CampaignService.Events;
using InboxHero.SegmentationService.Grpc.Protos.Segments;

namespace InboxHero.CampaignService.EventHandlers;

public class CampaignStartingDomainEventHandler(
    ILogger<CampaignStartingDomainEventHandler> logger,
    ICampaignRepository campaignRepository,
    ListSegmentContactsService.ListSegmentContactsServiceClient listCampaignServiceClient
    ) : IRequestHandler<CampaignStartingDomainEvent>
{
    private readonly ILogger<CampaignStartingDomainEventHandler> _logger = logger;
    private readonly ICampaignRepository _campaignRepository = campaignRepository;
    private readonly ListSegmentContactsService.ListSegmentContactsServiceClient _listCampaignServiceClient = listCampaignServiceClient;

    public async Task Handle(CampaignStartingDomainEvent request, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Handling CampaignStartingDomainEvent for CampaignId: {CampaignId}, TenantId: {TenantId}",
            request.CampaignId, request.TenantId);

        var campaign = await _campaignRepository.GetByIdAsync(request.CampaignId, request.TenantId, cancellationToken);
        if (campaign is null)
        {
            _logger.LogWarning("Campaign with ID: {CampaignId} not found for TenantId: {TenantId}", request.CampaignId, request.TenantId);
            return;

        }

        //  campaign.Starting();
        //  await _campaignRepository.UpdateAsync(campaign, cancellationToken);

        var allContacts = new List<Contact>();
        var page = 1;
        const int pageSize = 500;

        while (true)
        {
            var response = await _listCampaignServiceClient.ListSegmentContactsAsync(new ListSegmentContactsRequest
            {
                SegmentId = campaign.SegmentId.ToString(),
                TenantId = campaign.TenantId.ToString(),
                Page = page,
                PageSize = pageSize
            }, deadline: DateTime.UtcNow.AddMinutes(5), cancellationToken: cancellationToken);

            allContacts.AddRange(response.Contacts);

            if (response.Contacts.Count < pageSize || allContacts.Count >= response.TotalCount)
                break;

            page++;
        }

        _logger.LogInformation("Resolved {Count} contacts for CampaignId: {CampaignId}, SegmentId: {SegmentId}",
            allContacts.Count, request.CampaignId, campaign.SegmentId);
    }
}
