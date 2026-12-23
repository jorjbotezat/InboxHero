namespace InboxHero.JourneyService.Features.Journeys.GetHistory;

public sealed class GetJourneyHistoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/journeys/{id:guid}/history", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<IReadOnlyList<JourneyHistoryItem>>(StatusCodes.Status200OK)
            .WithTags("Journeys")
            .WithName(nameof(GetJourneyHistoryEndpoint))
            .WithSummary("Get chronological lifecycle and edit history from SQL Server temporal table");

    private static async Task<Ok<IReadOnlyList<JourneyHistoryItem>>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var entries = await sender.Send(new GetJourneyHistoryQuery(tenantContext.TenantId, id), cancellationToken);
        return TypedResults.Ok(entries);
    }
}

public sealed record JourneyHistoryItem(
    Guid JourneyId,
    string Name,
    string? Description,
    JourneyStatus Status,
    ReEnrollmentPolicy ReEnrollmentPolicy,
    int? ActiveVersionNumber,
    DateTime ValidFromUtc,
    DateTime ValidToUtc,
    DateTime? PublishedAt,
    DateTime? StoppedAt);
