using InboxHero.AnalyticsService.Features.Summaries.GenerateExecutiveSummary;

namespace InboxHero.AnalyticsService.Infrastructure.AI;

public sealed class CampaignExecutiveSummaryWorker(
    ICampaignExecutiveSummaryQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<CampaignExecutiveSummaryWorker> logger,
    TimeSpan? settlingDelay = null) : BackgroundService
{
    private readonly TimeSpan _settlingDelay = settlingDelay ?? TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var (tenantId, campaignId) in queue.DequeueAllAsync(stoppingToken))
        {
            await ProcessItemAsync(tenantId, campaignId, stoppingToken);
        }
    }

    private async Task ProcessItemAsync(Guid tenantId, Guid campaignId, CancellationToken stoppingToken)
    {
        try
        {
            if (_settlingDelay > TimeSpan.Zero)
            {
                await Task.Delay(_settlingDelay, stoppingToken);
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var command = new GenerateExecutiveSummaryCommand(campaignId, tenantId, ForceRegenerate: false);
            await sender.Send(command, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Background executive summary generation failed for CampaignId={CampaignId}", campaignId);
        }
        finally
        {
            queue.MarkCompleted(tenantId, campaignId);
        }
    }
}
