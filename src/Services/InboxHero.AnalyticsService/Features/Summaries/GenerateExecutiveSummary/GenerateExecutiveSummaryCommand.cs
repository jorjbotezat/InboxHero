using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
using InboxHero.AnalyticsService.Infrastructure.AI;

namespace InboxHero.AnalyticsService.Features.Summaries.GenerateExecutiveSummary;

public sealed record GenerateExecutiveSummaryCommand(
    Guid CampaignId,
    Guid TenantId,
    bool ForceRegenerate = true) : IRequest<CampaignExecutiveSummaryResponse?>;

public sealed class GenerateExecutiveSummaryCommandHandler(
    AnalyticsDbContext db,
    IMaterializedViewRefresher mvRefresher,
    ICampaignMetricsSnapshotReader metricsReader,
    ICampaignExecutiveSummaryGenerator generator,
    ICampaignMetricsBroadcaster broadcaster,
    ILogger<GenerateExecutiveSummaryCommandHandler> logger) : IRequestHandler<GenerateExecutiveSummaryCommand, CampaignExecutiveSummaryResponse?>
{
    public async Task<CampaignExecutiveSummaryResponse?> Handle(
        GenerateExecutiveSummaryCommand request,
        CancellationToken cancellationToken)
    {
        var existing = await db.CampaignExecutiveSummaries
            .FirstOrDefaultAsync(
                x => x.TenantId == request.TenantId && x.CampaignId == request.CampaignId,
                cancellationToken);

        if (!request.ForceRegenerate && existing?.Status == ExecutiveSummaryStatus.Completed)
        {
            return ExecutiveSummaryMapper.ToResponse(existing);
        }

        await RefreshViewsSafelyAsync(cancellationToken);

        var metricsInput = await metricsReader.ReadAsync(request.TenantId, request.CampaignId, cancellationToken);
        if (metricsInput is null)
        {
            return null;
        }

        var outcome = await generator.GenerateAsync(metricsInput, cancellationToken);
        return await PersistOrFallbackAsync(request, existing, metricsInput, outcome, cancellationToken);
    }

    private async Task RefreshViewsSafelyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await mvRefresher.RefreshAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Materialized view refresh failed before executive summary generation; continuing with available metrics");
        }
    }

    private async Task<CampaignExecutiveSummaryResponse> PersistOrFallbackAsync(
        GenerateExecutiveSummaryCommand request,
        CampaignExecutiveSummary? existing,
        CampaignMetricsInput metricsInput,
        ExecutiveSummaryGenerationOutcome outcome,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;

        if (outcome.Status != ExecutiveSummaryStatus.Completed && existing?.Status == ExecutiveSummaryStatus.Completed)
        {
            logger.LogWarning(
                "Regeneration returned {Status} for CampaignId={CampaignId}; preserving prior Completed executive summary",
                outcome.Status, request.CampaignId);
            return BuildNonPersistedFailureResponse(request, metricsInput, outcome, now);
        }

        var entity = existing ?? AddNewEntity(request.TenantId, request.CampaignId);
        ApplyOutcome(entity, metricsInput, outcome, now);

        entity = await SaveWithConcurrencyRecoveryAsync(request, entity, existing is null, metricsInput, outcome, now, cancellationToken);
        if (entity is null)
        {
            return BuildNonPersistedFailureResponse(request, metricsInput, outcome, now);
        }

        broadcaster.NotifyExecutiveSummaryUpdated(request.TenantId, request.CampaignId);

        return ExecutiveSummaryMapper.ToResponse(entity, metricsInput.Metrics);
    }

    private async Task<CampaignExecutiveSummary?> SaveWithConcurrencyRecoveryAsync(
        GenerateExecutiveSummaryCommand request,
        CampaignExecutiveSummary entity,
        bool wasNewInsert,
        CampaignMetricsInput metricsInput,
        ExecutiveSummaryGenerationOutcome outcome,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return entity;
        }
        catch (DbUpdateException ex) when (wasNewInsert)
        {
            logger.LogDebug(ex, "Concurrent insert detected for executive summary CampaignId={CampaignId}; reloading existing row", request.CampaignId);
            db.Entry(entity).State = EntityState.Detached;

            var concurrent = await db.CampaignExecutiveSummaries
                .FirstOrDefaultAsync(x => x.TenantId == request.TenantId && x.CampaignId == request.CampaignId, cancellationToken);
            if (concurrent is null)
            {
                throw;
            }

            if (outcome.Status != ExecutiveSummaryStatus.Completed && concurrent.Status == ExecutiveSummaryStatus.Completed)
            {
                return null;
            }

            ApplyOutcome(concurrent, metricsInput, outcome, now);
            await db.SaveChangesAsync(cancellationToken);
            return concurrent;
        }
    }

    private CampaignExecutiveSummary AddNewEntity(Guid tenantId, Guid campaignId)
    {
        var entity = CampaignExecutiveSummary.Create(tenantId, campaignId);
        db.CampaignExecutiveSummaries.Add(entity);
        return entity;
    }

    private static void ApplyOutcome(
        CampaignExecutiveSummary entity,
        CampaignMetricsInput metricsInput,
        ExecutiveSummaryGenerationOutcome outcome,
        DateTimeOffset timestamp)
    {
        var metricsJson = ExecutiveSummaryMapper.SerializeMetrics(metricsInput.Metrics);

        switch (outcome.Status)
        {
            case ExecutiveSummaryStatus.Completed:
                entity.MarkCompleted(
                    outcome.Verdict ?? ExecutiveVerdict.Healthy,
                    outcome.Headline,
                    outcome.Overview,
                    ExecutiveSummaryMapper.SerializeHighlights(outcome.Highlights),
                    ExecutiveSummaryMapper.SerializeLinkTakeaways(outcome.LinkTakeaways),
                    ExecutiveSummaryMapper.SerializeRecommendations(outcome.Recommendations),
                    metricsJson,
                    outcome.ModelId,
                    timestamp);
                break;

            case ExecutiveSummaryStatus.Unavailable:
                entity.MarkUnavailable(
                    outcome.FailureReason ?? "AI executive summary generation is unavailable.",
                    metricsJson,
                    timestamp);
                break;

            default:
                entity.MarkFailed(
                    outcome.FailureReason ?? "AI executive summary generation failed.",
                    metricsJson,
                    timestamp);
                break;
        }
    }

    private static CampaignExecutiveSummaryResponse BuildNonPersistedFailureResponse(
        GenerateExecutiveSummaryCommand request,
        CampaignMetricsInput metricsInput,
        ExecutiveSummaryGenerationOutcome outcome,
        DateTimeOffset timestamp) =>
        new(
            request.CampaignId,
            request.TenantId,
            outcome.Status,
            null,
            string.Empty,
            string.Empty,
            [],
            [],
            [],
            metricsInput.Metrics,
            null,
            outcome.FailureReason,
            timestamp,
            timestamp);
}
