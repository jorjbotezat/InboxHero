using Grpc.Core;

using InboxHero.CampaignService.Grpc.Protos.Campaign;

using Microsoft.AspNetCore.Authorization;

namespace InboxHero.CampaignService.Grpc.Services;

public sealed class CampaignGrpcService(
    CampaignDbContext dbContext,
    ILogger<CampaignGrpcService> logger) : ListCampaignsService.ListCampaignsServiceBase
{
    private const int DefaultPageSize = 100;

    [AllowAnonymous]
    public override async Task ListCampaigns(
        ListCampaignsRequest request,
        IServerStreamWriter<ListCampaignsBatch> responseStream,
        ServerCallContext context)
    {
        var scheduledBefore = request.ScheduledBefore?.ToDateTime() ?? DateTime.UtcNow;
        var pageSize = request.PageSize > 0 ? request.PageSize : DefaultPageSize;

        logger.LogInformation(
            "Streaming scheduled campaigns before {ScheduledBefore} (pageSize={PageSize})",
            scheduledBefore, pageSize);

        Guid lastId = Guid.Empty;
        int totalStreamed = 0;

        while (!context.CancellationToken.IsCancellationRequested)
        {
            var page = await dbContext.Campaigns
                .Where(c => c.Status == CampaignStatus.Scheduled
                          && c.ScheduledAt <= scheduledBefore
                          && c.Id > lastId)
                .OrderBy(c => c.Id)
                .Take(pageSize)
                .Select(c => new { c.Id, c.TenantId })
                .ToListAsync(context.CancellationToken);

            if (page.Count == 0)
            {
                break;
            }

            var batch = new ListCampaignsBatch();
            batch.Campaigns.AddRange(page.Select(c =>
                new Protos.Campaign.Campaign
                {
                    CampaignId = c.Id.ToString(),
                    TenantId = c.TenantId.ToString()
                }));

            await responseStream.WriteAsync(batch, context.CancellationToken);

            totalStreamed += page.Count;
            lastId = page[^1].Id;

            if (page.Count < pageSize)
            {
                break;
            }
        }

        logger.LogInformation("Streamed {Count} scheduled campaigns", totalStreamed);
    }
}
