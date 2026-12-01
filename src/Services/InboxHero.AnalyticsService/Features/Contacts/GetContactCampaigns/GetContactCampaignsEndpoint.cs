namespace InboxHero.AnalyticsService.Features.Contacts.GetContactCampaigns;

public sealed class GetContactCampaignsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/contacts/{contactId:guid}/campaigns",
            async (
                Guid contactId,
                ISender sender,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(contactId, sender, tenantContext, cancellationToken))
            .Produces<IReadOnlyList<ContactCampaignEngagementResponse>>(StatusCodes.Status200OK)
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics")
            .WithName(nameof(GetContactCampaignsEndpoint))
            .WithSummary("Get campaigns and engagement history for a contact")
            .WithDescription("Returns all campaigns a contact was part of along with email open status, timestamps, and clicked links.");
    }

    private static async Task<Ok<IReadOnlyList<ContactCampaignEngagementResponse>>> HandleAsync(
        Guid contactId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new GetContactCampaignsQuery(contactId, tenantContext.TenantId);
        var result = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(result);
    }
}

public sealed record ContactCampaignEngagementResponse(
    Guid CampaignId,
    string DeliveryStatus,
    DateTimeOffset? SentAt,
    DateTimeOffset CampaignCreatedAt,
    bool HasOpened,
    int OpenCount,
    DateTimeOffset? FirstOpenedAt,
    DateTimeOffset? LastOpenedAt,
    IReadOnlyList<DateTimeOffset> OpenTimestamps,
    bool HasClicked,
    int TotalClicks,
    DateTimeOffset? LastClickedAt,
    IReadOnlyList<ContactCampaignLinkClickResponse> ClickedLinks);

public sealed record ContactCampaignLinkClickResponse(
    Guid? LinkId,
    string Url,
    int ClickCount,
    DateTimeOffset FirstClickedAt,
    DateTimeOffset LastClickedAt,
    IReadOnlyList<DateTimeOffset> ClickTimestamps);
