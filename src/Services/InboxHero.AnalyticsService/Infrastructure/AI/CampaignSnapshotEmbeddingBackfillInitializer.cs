namespace InboxHero.AnalyticsService.Infrastructure.AI;

public static class CampaignSnapshotEmbeddingBackfillInitializer
{
    private const int BatchLimit = 200;

    public static async Task BackfillMissingEmbeddingsAsync(
        AnalyticsDbContext dbContext,
        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var snapshots = await dbContext.CampaignSnapshots
            .AsTracking()
            .Where(s => s.Embedding == null)
            .Take(BatchLimit)
            .ToListAsync(cancellationToken);

        if (snapshots.Count == 0)
        {
            return;
        }

        var linksByCampaign = await LoadLinksByCampaignAsync(dbContext, snapshots, cancellationToken);
        var texts = BuildEmbeddingTexts(snapshots, linksByCampaign);
        var vectors = await GenerateBatchVectorsSafeAsync(embeddingGenerator, texts, logger, cancellationToken);

        for (var i = 0; i < snapshots.Count; i++)
        {
            snapshots[i].Embedding = vectors[i];
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Backfilled embeddings for {Count} campaign snapshots.", snapshots.Count);
    }

    private static async Task<Dictionary<(Guid TenantId, Guid CampaignId), List<string>>> LoadLinksByCampaignAsync(
        AnalyticsDbContext dbContext,
        List<CampaignSnapshot> snapshots,
        CancellationToken cancellationToken)
    {
        var tenantIds = snapshots.Select(s => s.TenantId).Distinct().ToList();
        var campaignIds = snapshots.Select(s => s.CampaignId).Distinct().ToList();

        var links = await dbContext.CampaignLinks
            .AsNoTracking()
            .Where(l => tenantIds.Contains(l.TenantId) && campaignIds.Contains(l.CampaignId))
            .OrderBy(l => l.Position)
            .ToListAsync(cancellationToken);

        return links
            .GroupBy(l => (l.TenantId, l.CampaignId))
            .ToDictionary(g => g.Key, g => g.Select(l => l.OriginalUrl).ToList());
    }

    private static List<string> BuildEmbeddingTexts(
        List<CampaignSnapshot> snapshots,
        Dictionary<(Guid TenantId, Guid CampaignId), List<string>> linksByCampaign) =>
        snapshots.ConvertAll(s =>
        {
            linksByCampaign.TryGetValue((s.TenantId, s.CampaignId), out var urls);
            return CampaignTargetEmbeddingTextBuilder.Build(s.CampaignName, s.Subject, urls);
        });

    private static async Task<List<Vector>> GenerateBatchVectorsSafeAsync(
        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
        List<string> texts,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            var generated = await embeddingGenerator.GenerateAsync(texts, cancellationToken: cancellationToken);
            if (generated.Count == texts.Count)
            {
                return MapGeneratedVectors(generated, texts);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Batch campaign snapshot embedding backfill failed; falling back to deterministic vectors.");
        }

        return [.. texts.Select(t => new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector(t)))];
    }

    private static List<Vector> MapGeneratedVectors(
        GeneratedEmbeddings<Embedding<float>> generated,
        List<string> texts)
    {
        List<Vector> result = [with(capacity: texts.Count)];
        for (var i = 0; i < texts.Count; i++)
        {
            var vec = generated[i].Vector;
            result.Add(vec.Length == DeterministicEmbeddingHelper.DefaultDimensions
                ? new Vector(vec.ToArray())
                : new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector(texts[i])));
        }

        return result;
    }
}
