namespace InboxHero.AnalyticsService.Infrastructure.Exports;

public interface ICampaignExcelWorkbookBuilder
{
    Task<CampaignExcelExportResult> BuildAndUploadAsync(
        Guid tenantId,
        Guid campaignId,
        Guid jobId,
        Action<long, long?>? onProgress = null,
        CancellationToken cancellationToken = default);
}
