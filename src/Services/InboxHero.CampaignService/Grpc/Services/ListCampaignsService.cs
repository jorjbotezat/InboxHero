using Grpc.Core;

using InboxHero.CampaignService.Grpc.Protos.Campaign;

using Microsoft.AspNetCore.Authorization;

namespace InboxHero.CampaignService.Grpc.Services;

public sealed class CampaignGrpcService(
    ICampaignRepository campaignRepository,
    ILogger<CampaignGrpcService> logger) : ListCampaignsService.ListCampaignsServiceBase
{
    private readonly ICampaignRepository _campaignRepository = campaignRepository;
    private readonly ILogger<CampaignGrpcService> _logger = logger;

    [AllowAnonymous]
    public override async Task<ListCampaignsResponse> ListCampaigns(
        ListCampaignsRequest request,
        ServerCallContext context)
    {
        _logger.LogInformation(
            "Getting scheduled campaigns before {ScheduledBefore}",
            request.ScheduledBefore);

        var scheduledBefore = request.ScheduledBefore?.ToDateTime() ?? DateTime.UtcNow;

        // Get scheduled campaigns that are scheduled before the specified date
        var scheduledCampaigns = await _campaignRepository.GetScheduledCampaignsAsync(
            currentTime: scheduledBefore,
            cancellationToken: context.CancellationToken);

        var response = new ListCampaignsResponse();
        response.Campaigns.AddRange(scheduledCampaigns
            .Select(c => new Protos.Campaign.Campaign { CampaignId = c.Id.ToString(), TenantId = c.TenantId.ToString() })
            );

        _logger.LogInformation(
            "Found {Count} scheduled campaigns",
            response.Campaigns.Count);

        return response;
    }
}
