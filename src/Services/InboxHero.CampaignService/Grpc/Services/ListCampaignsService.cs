using Grpc.Core;

using InboxHero.CampaignService.Grpc.Protos.Campaign;

using Microsoft.AspNetCore.Authorization;

namespace InboxHero.CampaignService.Grpc.Services;

public sealed class CampaignGrpcService(
    CampaignDbContext dbContext,
    ILogger<CampaignGrpcService> logger) : ListCampaignsService.ListCampaignsServiceBase
{
    [AllowAnonymous]
    public override async Task<ListCampaignsResponse> ListCampaigns(
        ListCampaignsRequest request,
        ServerCallContext context)
    {
        logger.LogInformation(
            "Getting scheduled campaigns before {ScheduledBefore}",
            request.ScheduledBefore);

        var scheduledBefore = request.ScheduledBefore?.ToDateTime() ?? DateTime.UtcNow;

        // Get scheduled campaigns that are scheduled before the specified date
        var scheduledCampaigns = await dbContext.Campaigns
            .Where(c => c.Status == CampaignStatus.Scheduled && c.ScheduledAt <= scheduledBefore)
            .ToListAsync(context.CancellationToken);

        var response = new ListCampaignsResponse();
        response.Campaigns.AddRange(scheduledCampaigns
            .Select(c => new Protos.Campaign.Campaign { CampaignId = c.Id.ToString(), TenantId = c.TenantId.ToString() })
            );

        logger.LogInformation(
            "Found {Count} scheduled campaigns",
            response.Campaigns.Count);

        return response;
    }
}
