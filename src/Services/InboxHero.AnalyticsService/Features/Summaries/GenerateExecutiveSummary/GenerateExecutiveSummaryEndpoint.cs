using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace InboxHero.AnalyticsService.Features.Summaries.GenerateExecutiveSummary;

public sealed class GenerateExecutiveSummaryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/analytics/campaigns/{campaignId:guid}/executive-summary",
            async (
                Guid campaignId,
                [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] GenerateExecutiveSummaryRequest? request,
                ISender sender,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(campaignId, request, sender, tenantContext, cancellationToken))
            .Produces<CampaignExecutiveSummaryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics")
            .WithName(nameof(GenerateExecutiveSummaryEndpoint))
            .WithSummary("Generate or regenerate campaign AI executive summary")
            .WithDescription("Refreshes campaign metrics and generates an AI executive summary with actionable recommendations, returning graceful status when AI is unavailable.");
    }

    private static async Task<Results<Ok<CampaignExecutiveSummaryResponse>, NotFound>> HandleAsync(
        Guid campaignId,
        GenerateExecutiveSummaryRequest? request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var forceRegenerate = request?.ForceRegenerate ?? true;
        var command = new GenerateExecutiveSummaryCommand(campaignId, tenantContext.TenantId, forceRegenerate);
        var result = await sender.Send(command, cancellationToken);

        return result is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(result);
    }
}

public sealed record GenerateExecutiveSummaryRequest(bool ForceRegenerate = true);
