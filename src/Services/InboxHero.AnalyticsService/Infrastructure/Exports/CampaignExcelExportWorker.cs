using System.Threading.Channels;

namespace InboxHero.AnalyticsService.Infrastructure.Exports;

public sealed class CampaignExcelExportWorker(
    Channel<CampaignExcelExportWorkItem> channel,
    IServiceScopeFactory scopeFactory,
    IExportJobCoordinator coordinator,
    ExportDownloadSigner signer,
    TimeProvider timeProvider,
    ILogger<CampaignExcelExportWorker> logger) : BackgroundService
{
    internal async Task ProcessWorkItemAsync(CampaignExcelExportWorkItem item, CancellationToken cancellationToken)
    {
        try
        {
            coordinator.UpdateProgress(item.TenantId, item.JobId, processedRows: 0);

            await using var scope = scopeFactory.CreateAsyncScope();
            var builder = scope.ServiceProvider.GetRequiredService<ICampaignExcelWorkbookBuilder>();

            var result = await builder.BuildAndUploadAsync(
                item.TenantId,
                item.CampaignId,
                item.JobId,
                onProgress: (processed, total) => coordinator.UpdateProgress(item.TenantId, item.JobId, processed, total),
                cancellationToken: cancellationToken);

            var queryString = signer.BuildQueryString(item.TenantId, item.JobId, result.FileName);
            var downloadUrl = $"/api/analytics/exports/{item.JobId}/download?tenantId={item.TenantId}&{queryString}";
            var expiresAt = timeProvider.GetUtcNow().Add(ExportBlobStorage.DefaultRetention);

            coordinator.MarkCompleted(
                item.TenantId,
                item.JobId,
                result.FileName,
                CampaignExcelWorkbookBuilder.ExcelContentType,
                result.FileSizeBytes,
                downloadUrl,
                expiresAt,
                result.TotalRowsWritten);

            logger.LogInformation(
                "Completed campaign Excel export JobId={JobId} CampaignId={CampaignId} Rows={Rows} SizeBytes={SizeBytes}",
                item.JobId, item.CampaignId, result.TotalRowsWritten, result.FileSizeBytes);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Campaign Excel export failed for JobId={JobId} CampaignId={CampaignId}",
                item.JobId, item.CampaignId);
            coordinator.MarkFailed(item.TenantId, item.JobId, "Failed to generate campaign Excel export.");
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in channel.Reader.ReadAllAsync(stoppingToken))
        {
            await ProcessWorkItemAsync(item, stoppingToken);
        }
    }
}
