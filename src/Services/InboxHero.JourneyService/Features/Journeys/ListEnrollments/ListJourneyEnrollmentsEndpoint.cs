namespace InboxHero.JourneyService.Features.Journeys.ListEnrollments;

public sealed class ListJourneyEnrollmentsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/journeys/{id:guid}/enrollments", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<PaginatedResult<JourneyEnrollmentItem>>(StatusCodes.Status200OK)
            .WithTags("Journeys")
            .WithName(nameof(ListJourneyEnrollmentsEndpoint))
            .WithSummary("List paginated enrollments for a journey");

    private static async Task<Ok<PaginatedResult<JourneyEnrollmentItem>>> HandleAsync(
        Guid id,
        [AsParameters] PaginationRequest pagination,
        [FromQuery] JourneyEnrollmentStatus? status,
        [FromQuery] string? nodeId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ListJourneyEnrollmentsQuery(tenantContext.TenantId, id, pagination.Page, pagination.PageSize, status, nodeId),
            cancellationToken);

        return TypedResults.Ok(result);
    }
}

public sealed record JourneyStepTimelineItem(
    string NodeId,
    JourneyNodeType NodeType,
    JourneyStepOutcome Outcome,
    DateTime OccurredAtUtc);

public sealed record JourneyEnrollmentItem(
    Guid Id,
    Guid ContactId,
    int VersionNumber,
    int EnrollmentNumber,
    string CurrentNodeId,
    JourneyEnrollmentStatus Status,
    DateTime? NextWakeAtUtc,
    DateTime EnrolledAtUtc,
    DateTime? CompletedAtUtc,
    JourneyExitReason ExitReason,
    string? LastError,
    IReadOnlyList<JourneyStepTimelineItem> Steps);
