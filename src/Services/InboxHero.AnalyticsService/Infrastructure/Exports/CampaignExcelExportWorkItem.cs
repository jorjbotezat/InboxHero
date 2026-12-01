namespace InboxHero.AnalyticsService.Infrastructure.Exports;

public sealed record CampaignExcelExportWorkItem(
    Guid JobId,
    Guid TenantId,
    Guid CampaignId);
