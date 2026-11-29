using System.Threading.Channels;

using InboxHero.AnalyticsService.Infrastructure.Exports;

namespace InboxHero.AnalyticsService.Features.Exports.StartCampaignExcel;

public sealed record StartCampaignExcelExportCommand(
    Guid TenantId,
    Guid CampaignId) : IRequest<StartCampaignExcelExportResponse>;

public sealed class StartCampaignExcelExportCommandHandler(
    IExportJobCoordinator coordinator,
    Channel<CampaignExcelExportWorkItem> channel)
    : IRequestHandler<StartCampaignExcelExportCommand, StartCampaignExcelExportResponse>
{
    public async Task<StartCampaignExcelExportResponse> Handle(
        StartCampaignExcelExportCommand request,
        CancellationToken cancellationToken)
    {
        var snapshot = coordinator.CreateJob(request.TenantId);
        var workItem = new CampaignExcelExportWorkItem(snapshot.JobId, request.TenantId, request.CampaignId);
        await channel.Writer.WriteAsync(workItem, cancellationToken);

        return new StartCampaignExcelExportResponse(snapshot.JobId);
    }
}
