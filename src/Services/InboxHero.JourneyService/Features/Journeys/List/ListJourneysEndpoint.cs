namespace InboxHero.JourneyService.Features.Journeys.List;

public sealed class ListJourneysEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/journeys", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<PaginatedResult<JourneyListItem>>(StatusCodes.Status200OK)
            .WithTags("Journeys")
            .WithName(nameof(ListJourneysEndpoint))
            .WithSummary("List journeys");

    private static async Task<Ok<PaginatedResult<JourneyListItem>>> HandleAsync(
        [AsParameters] PaginationRequest pagination,
        [FromQuery] JourneyStatus? status,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListJourneysQuery(tenantContext.TenantId, pagination.Page, pagination.PageSize, status),
            cancellationToken);

        return TypedResults.Ok(result);
    }
}

public sealed record JourneyListItem(
    Guid Id,
    string Name,
    string? Description,
    JourneyStatus Status,
    ReEnrollmentPolicy ReEnrollmentPolicy,
    int? ActiveVersionNumber,
    JourneyTriggerType? TriggerType,
    int TotalEnrolled,
    int ActiveCount,
    int CompletedCount,
    DateTime? PublishedAt,
    DateTime CreatedAt,
    DateTime? LastModifiedAt);
