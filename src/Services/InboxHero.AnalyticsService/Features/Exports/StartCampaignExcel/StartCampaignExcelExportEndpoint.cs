namespace InboxHero.AnalyticsService.Features.Exports.StartCampaignExcel;

public sealed class StartCampaignExcelExportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/analytics/campaigns/{campaignId:guid}/export/excel",
            async (
                Guid campaignId,
                ISender sender,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(campaignId, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .Produces<StartCampaignExcelExportResponse>(StatusCodes.Status202Accepted)
            .WithTags("Analytics Exports")
            .WithName(nameof(StartCampaignExcelExportEndpoint))
            .WithSummary("Start asynchronous campaign Excel export")
            .WithDescription("Enqueues a background job that generates a multi-sheet .xlsx analytics workbook for the campaign.");
    }

    internal static async Task<Accepted<StartCampaignExcelExportResponse>> HandleAsync(
        Guid campaignId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new StartCampaignExcelExportCommand(tenantContext.TenantId, campaignId);
        var result = await sender.Send(command, cancellationToken);
        return TypedResults.Accepted($"/api/analytics/exports/{result.JobId}/stream", result);
    }
}

public sealed record StartCampaignExcelExportResponse(Guid JobId);
