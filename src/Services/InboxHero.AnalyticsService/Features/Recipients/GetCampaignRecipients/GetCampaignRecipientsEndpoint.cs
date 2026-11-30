namespace InboxHero.AnalyticsService.Features.Recipients.GetCampaignRecipients;

public sealed class GetCampaignRecipientsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/campaigns/{campaignId:guid}/recipients",
            async (
                Guid campaignId,
                [AsParameters] PaginationRequest pagination,
                [FromQuery] string? filter,
                ISender sender,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(campaignId, pagination, filter, sender, tenantContext, cancellationToken))
            .Produces<PaginatedResult<CampaignRecipientEngagementResponse>>(StatusCodes.Status200OK)
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics")
            .WithName(nameof(GetCampaignRecipientsEndpoint))
            .WithSummary("Get campaign recipient engagement details")
            .WithDescription("Returns paginated recipient contact details and per-contact send, open, and link click metrics for a campaign. Optional filter: all, sent, opened, clicked, failed.");
    }

    private static async Task<Ok<PaginatedResult<CampaignRecipientEngagementResponse>>> HandleAsync(
        Guid campaignId,
        PaginationRequest pagination,
        string? filter,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new GetCampaignRecipientsQuery(
            campaignId,
            tenantContext.TenantId,
            pagination.Page,
            pagination.PageSize,
            filter);

        var result = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(result);
    }
}

public sealed record CampaignRecipientEngagementResponse(
    Guid ContactId,
    string Email,
    string? FirstName,
    string? LastName,
    string? Company,
    string DeliveryStatus,
    DateTimeOffset? SentAt,
    int OpenCount,
    DateTimeOffset? FirstOpenedAt,
    DateTimeOffset? LastOpenedAt,
    int ClickCount,
    DateTimeOffset? LastClickedAt,
    IReadOnlyList<string> ClickedUrls);
