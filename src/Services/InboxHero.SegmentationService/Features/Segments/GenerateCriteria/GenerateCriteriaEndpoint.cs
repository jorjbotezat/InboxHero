namespace InboxHero.SegmentationService.Features.Segments.GenerateCriteria;

public sealed class GenerateCriteriaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/segments/generate-criteria",
                async (
                    GenerateSegmentCriteriaRequest request,
                    ISender sender,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(request, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<GenerateSegmentCriteriaResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithTags(nameof(Segment))
            .WithName(nameof(GenerateCriteriaEndpoint))
            .WithSummary("Generate segment criteria from natural language")
            .WithDescription("Translates a natural-language audience prompt into validated segment criteria, resolved campaign/custom-field metadata, and a live preview contact count.");
    }

    internal static async Task<Results<Ok<GenerateSegmentCriteriaResponse>, ProblemHttpResult>> HandleAsync(
        GenerateSegmentCriteriaRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new GenerateSegmentCriteriaCommand(tenantContext.TenantId, request.Prompt);
        var result = await sender.Send(command, cancellationToken);

        if (result.IsUnavailable)
        {
            return TypedResults.Problem(
                title: "AI segmentation unavailable",
                detail: result.UnavailableReason,
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return TypedResults.Ok(result.Response!);
    }
}

public sealed record GenerateSegmentCriteriaRequest(
    [Required(ErrorMessage = "Prompt is required")]
    [MinLength(3, ErrorMessage = "Prompt must be at least 3 characters")]
    [MaxLength(1000, ErrorMessage = "Prompt cannot exceed 1000 characters")]
    string Prompt);

public sealed record GenerateSegmentCriteriaResponse(
    Criteria Criteria,
    string SuggestedName,
    string Explanation,
    long PreviewContactCount,
    IReadOnlyList<ResolvedCampaignMetadataItem> ResolvedCampaigns,
    IReadOnlyList<ResolvedCustomFieldItem> ResolvedCustomFields,
    IReadOnlyList<string> Warnings,
    string? ModelId);

public sealed record ResolvedCampaignMetadataItem(
    Guid CampaignId,
    string CampaignName,
    string Subject,
    IReadOnlyList<ResolvedCampaignLinkItem> Links);

public sealed record ResolvedCampaignLinkItem(
    Guid LinkId,
    string OriginalUrl);

public sealed record ResolvedCustomFieldItem(
    string Name,
    string DisplayName,
    ContactFieldType Type,
    string FieldPath);
