namespace InboxHero.SegmentationService.Features.Segments.GenerateCriteria;

public sealed record GenerateSegmentCriteriaCommand(
    Guid TenantId,
    string Prompt) : IRequest<GenerateSegmentCriteriaResult>;

public sealed class GenerateSegmentCriteriaCommandHandler(
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    ISegmentPromptMemoryService promptMemoryService,
    CampaignTargets.CampaignTargetsClient campaignTargetsClient,
    ContactSchemaGrpc.ContactSchemaGrpcClient contactSchemaClient,
    ISegmentCriteriaAiGenerator aiGenerator,
    ISegmentSearchService searchService,
    ILogger<GenerateSegmentCriteriaCommandHandler> logger) : IRequestHandler<GenerateSegmentCriteriaCommand, GenerateSegmentCriteriaResult>
{
    public async Task<GenerateSegmentCriteriaResult> Handle(
        GenerateSegmentCriteriaCommand request,
        CancellationToken cancellationToken)
    {
        var prompt = ValidateAndTrimPrompt(request.Prompt);
        var embedding = await GeneratePromptEmbeddingAsync(prompt, cancellationToken);

        var examplesTask = promptMemoryService.GetFewShotExamplesAsync(
            request.TenantId, new Vector(embedding), maxExamples: 3, cancellationToken);
        var campaignsTask = FetchCandidateCampaignsSafeAsync(request.TenantId, prompt, embedding, cancellationToken);
        var customFieldsTask = FetchCustomFieldsSafeAsync(request.TenantId, cancellationToken);
        await Task.WhenAll(examplesTask, campaignsTask, customFieldsTask);

        var fewShotExamples = await examplesTask;
        var allowedCampaigns = await campaignsTask;
        var allowedCustomFields = await customFieldsTask;

        var outcome = await aiGenerator.GenerateAsync(
            prompt, allowedCustomFields, allowedCampaigns, fewShotExamples, cancellationToken);

        return await FinalizeOutcomeAsync(request.TenantId, prompt, outcome, allowedCustomFields, allowedCampaigns, cancellationToken);
    }

    private async Task<GenerateSegmentCriteriaResult> FinalizeOutcomeAsync(
        Guid tenantId,
        string prompt,
        SegmentAiGenerationOutcome outcome,
        List<ResolvedCustomFieldItem> allowedCustomFields,
        List<SegmentAiCandidateCampaign> allowedCampaigns,
        CancellationToken cancellationToken)
    {
        if (outcome.IsUnavailable)
        {
            return GenerateSegmentCriteriaResult.Unavailable(
                outcome.UnavailableReason ?? "AI segmentation service is temporarily unavailable.");
        }

        if (outcome.Draft is null)
        {
            throw new BadRequestException(outcome.FailureReason ?? "AI could not generate valid segment criteria.");
        }

        var validation = SegmentCriteriaAiValidator.ValidateAndPrune(outcome.Draft, allowedCustomFields, allowedCampaigns);
        if (validation.Criteria is null)
        {
            throw new BadRequestException(BuildValidationFailureMessage(validation));
        }

        var (previewCount, previewWarning) = await GetPreviewCountSafeAsync(tenantId, validation.Criteria, cancellationToken);
        var response = new GenerateSegmentCriteriaResponse(
            Criteria: validation.Criteria,
            SuggestedName: ResolveSuggestedName(outcome.Draft.SuggestedName, prompt),
            Explanation: ResolveExplanation(outcome.Draft.Explanation),
            PreviewContactCount: previewCount,
            ResolvedCampaigns: ResolveReferencedCampaigns(validation.Criteria, allowedCampaigns),
            ResolvedCustomFields: allowedCustomFields,
            Warnings: CombineWarnings(validation.Warnings, previewWarning),
            ModelId: outcome.ModelId);

        return GenerateSegmentCriteriaResult.Success(response);
    }

    private async Task<float[]> GeneratePromptEmbeddingAsync(string prompt, CancellationToken cancellationToken)
    {
        try
        {
            var generated = await embeddingGenerator.GenerateAsync([prompt], cancellationToken: cancellationToken);
            if (generated.Count > 0 && generated[0].Vector.Length > 0)
            {
                return generated[0].Vector.ToArray();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Embedding generator failed for segment prompt; using deterministic fallback vector.");
        }

        return DeterministicEmbeddingHelper.GenerateDeterministicVector(prompt);
    }

    private async Task<List<SegmentAiCandidateCampaign>> FetchCandidateCampaignsSafeAsync(
        Guid tenantId,
        string prompt,
        float[] embedding,
        CancellationToken cancellationToken)
    {
        try
        {
            SearchCampaignTargetsRequest grpcRequest = new()
            {
                TenantId = tenantId.ToString("D"),
                PromptText = prompt,
                MaxResults = 10
            };
            grpcRequest.PromptEmbedding.AddRange(embedding);

            var response = await campaignTargetsClient.SearchCampaignTargetsAsync(grpcRequest, cancellationToken: cancellationToken);
            return MapCandidateCampaigns(response);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to fetch candidate campaigns from AnalyticsService for tenant {TenantId}; continuing without campaign targets.", tenantId);
            return [];
        }
    }

    private async Task<List<ResolvedCustomFieldItem>> FetchCustomFieldsSafeAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        try
        {
            GetContactSchemaGrpcRequest grpcRequest = new() { TenantId = tenantId.ToString("D") };
            var response = await contactSchemaClient.GetContactSchemaAsync(grpcRequest, cancellationToken: cancellationToken);
            return MapCustomFields(response);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to fetch contact custom field schema from ContactManagementApi for tenant {TenantId}; continuing with standard fields only.", tenantId);
            return [];
        }
    }

    private async Task<(long Count, string? Warning)> GetPreviewCountSafeAsync(
        Guid tenantId,
        Criteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var count = await searchService.GetContactCountAsync(tenantId, criteria, cancellationToken);
            return (count, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to compute live preview contact count for tenant {TenantId}.", tenantId);
            return (0L, "Live contact count preview is temporarily unavailable.");
        }
    }

    private static string ValidateAndTrimPrompt(string? prompt)
    {
        var trimmed = prompt?.Trim() ?? string.Empty;
        if (trimmed.Length < 3)
        {
            throw new BadRequestException("Prompt must be at least 3 characters.");
        }

        if (trimmed.Length > 1000)
        {
            throw new BadRequestException("Prompt cannot exceed 1000 characters.");
        }

        return trimmed;
    }

    private static List<SegmentAiCandidateCampaign> MapCandidateCampaigns(SearchCampaignTargetsResponse response)
    {
        List<SegmentAiCandidateCampaign> campaigns = [];
        foreach (var match in response.Campaigns)
        {
            if (!Guid.TryParse(match.CampaignId, out var campaignId) || campaignId == Guid.Empty)
            {
                continue;
            }

            List<ResolvedCampaignLinkItem> links = [];
            foreach (var link in match.Links)
            {
                if (Guid.TryParse(link.LinkId, out var linkId) && linkId != Guid.Empty)
                {
                    links.Add(new ResolvedCampaignLinkItem(linkId, link.OriginalUrl));
                }
            }

            campaigns.Add(new SegmentAiCandidateCampaign(campaignId, match.CampaignName, match.Subject, links));
        }

        return campaigns;
    }

    private static List<ResolvedCustomFieldItem> MapCustomFields(GetContactSchemaGrpcResponse response)
    {
        List<ResolvedCustomFieldItem> fields = [];
        foreach (var field in response.Fields)
        {
            if (string.IsNullOrWhiteSpace(field.Name)
                || !Enum.TryParse<ContactFieldType>(field.FieldType, ignoreCase: true, out var fieldType))
            {
                continue;
            }

            var displayName = string.IsNullOrWhiteSpace(field.DisplayName) ? field.Name : field.DisplayName;
            var fieldPath = ContactFieldPathResolver.BuildCustomFieldPath(fieldType, field.Name);
            fields.Add(new ResolvedCustomFieldItem(field.Name, displayName, fieldType, fieldPath));
        }

        return fields;
    }

    private static List<ResolvedCampaignMetadataItem> ResolveReferencedCampaigns(
        Criteria criteria,
        List<SegmentAiCandidateCampaign> allowedCampaigns)
    {
        HashSet<Guid> referencedIds = [];
        CollectReferencedCampaignIds(criteria, referencedIds);
        if (referencedIds.Count == 0)
        {
            return [];
        }

        return [.. allowedCampaigns
            .Where(c => referencedIds.Contains(c.CampaignId))
            .Select(c => new ResolvedCampaignMetadataItem(c.CampaignId, c.CampaignName, c.Subject, c.Links))];
    }

    private static void CollectReferencedCampaignIds(Criteria criteria, HashSet<Guid> referencedIds)
    {
        if (criteria.SubCriteria is { Count: > 0 })
        {
            foreach (var sub in criteria.SubCriteria)
            {
                CollectReferencedCampaignIds(sub, referencedIds);
            }

            return;
        }

        if (criteria.Operation is null
            || !CampaignEngagementValueParser.IsEngagementOperation(criteria.Operation.Value)
            || string.IsNullOrWhiteSpace(criteria.Value))
        {
            return;
        }

        var colonIndex = criteria.Value.IndexOf(':');
        var rawId = colonIndex >= 0 ? criteria.Value.AsSpan(0, colonIndex) : criteria.Value.AsSpan();
        if (Guid.TryParse(rawId.Trim(), out var campaignId) && campaignId != Guid.Empty)
        {
            referencedIds.Add(campaignId);
        }
    }

    private static string BuildValidationFailureMessage(SegmentAiValidationResult validation) =>
        validation.Warnings.Count > 0
            ? $"{validation.FailureReason} ({string.Join(" ", validation.Warnings)})"
            : validation.FailureReason ?? "No valid segment criteria could be generated.";

    private static string ResolveSuggestedName(string? aiSuggestedName, string prompt)
    {
        if (!string.IsNullOrWhiteSpace(aiSuggestedName))
        {
            var trimmed = aiSuggestedName.Trim();
            return trimmed.Length <= 200 ? trimmed : trimmed[..200];
        }

        return prompt.Length <= 60 ? prompt : prompt[..60];
    }

    private static string ResolveExplanation(string? aiExplanation) =>
        string.IsNullOrWhiteSpace(aiExplanation)
            ? "Generated segment criteria from your prompt."
            : aiExplanation.Trim();

    private static List<string> CombineWarnings(IReadOnlyList<string> validationWarnings, string? previewWarning)
    {
        List<string> warnings = [.. validationWarnings];
        if (!string.IsNullOrWhiteSpace(previewWarning))
        {
            warnings.Add(previewWarning);
        }

        return warnings;
    }
}
