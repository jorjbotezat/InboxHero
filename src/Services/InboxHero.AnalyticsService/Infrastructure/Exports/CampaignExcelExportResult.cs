namespace InboxHero.AnalyticsService.Infrastructure.Exports;

public sealed record CampaignExcelExportResult(
    string FileName,
    long FileSizeBytes,
    long TotalRowsWritten);
