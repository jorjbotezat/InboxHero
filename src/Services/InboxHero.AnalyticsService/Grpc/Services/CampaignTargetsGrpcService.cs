namespace InboxHero.AnalyticsService.Grpc.Services;

public sealed class CampaignTargetsGrpcService(AnalyticsDbContext dbContext) : CampaignTargets.CampaignTargetsBase
{
    private const double KeywordBoostFloor = 0.85;
    private static readonly HashSet<string> StopTokens = new(
    [
        "http", "https", "www", "com", "org", "net",
        "the", "and", "for", "with", "from", "that", "this", "have", "has", "had", "did", "not", "any", "all", "who",
        "contacts", "contact", "customers", "customer", "users", "user", "leads", "lead", "people",
        "opened", "open", "clicked", "click", "campaign", "campaigns", "link", "links", "url", "email", "emails"
    ], StringComparer.Ordinal);

    public override async Task<SearchCampaignTargetsResponse> SearchCampaignTargets(
        SearchCampaignTargetsRequest request,
        ServerCallContext context)
    {
        var tenantId = ParseTenantId(request.TenantId);
        var maxResults = request.MaxResults <= 0 ? 10 : Math.Min(request.MaxResults, 25);
        var queryVector = ResolveQueryVector(request);

        var candidates = await CollectCandidatesAsync(
            tenantId,
            request.PromptText,
            queryVector,
            maxResults,
            context.CancellationToken);

        var selected = candidates.Values
            .OrderByDescending(c => c.Score)
            .ThenByDescending(c => c.Snapshot.CreatedAt)
            .Take(maxResults)
            .ToList();

        return await BuildResponseAsync(tenantId, selected, context.CancellationToken);
    }

    private static Guid ParseTenantId(string? rawTenantId)
    {
        if (Guid.TryParse(rawTenantId, out var tenantId) && tenantId != Guid.Empty)
        {
            return tenantId;
        }

        throw new RpcException(new Status(StatusCode.InvalidArgument, "A valid non-empty tenant_id is required."));
    }

    private static Vector? ResolveQueryVector(SearchCampaignTargetsRequest request)
    {
        if (request.PromptEmbedding.Count == DeterministicEmbeddingHelper.DefaultDimensions)
        {
            return new Vector(request.PromptEmbedding.ToArray());
        }

        if (!string.IsNullOrWhiteSpace(request.PromptText))
        {
            return new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector(request.PromptText));
        }

        return null;
    }

    private async Task<Dictionary<Guid, (CampaignSnapshot Snapshot, double Score)>> CollectCandidatesAsync(
        Guid tenantId,
        string? promptText,
        Vector? queryVector,
        int maxResults,
        CancellationToken cancellationToken)
    {
        Dictionary<Guid, (CampaignSnapshot Snapshot, double Score)> candidates = [];

        if (queryVector is not null)
        {
            await AddVectorCandidatesAsync(candidates, tenantId, queryVector, maxResults, cancellationToken);
        }

        var tokens = ExtractSearchTokens(promptText);
        if (tokens.Count > 0)
        {
            await AddKeywordCandidatesAsync(candidates, tenantId, tokens, queryVector, maxResults, cancellationToken);
        }

        await AddRecentFallbackAsync(candidates, tenantId, maxResults, cancellationToken);
        return candidates;
    }

    private async Task AddVectorCandidatesAsync(
        Dictionary<Guid, (CampaignSnapshot Snapshot, double Score)> candidates,
        Guid tenantId,
        Vector queryVector,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var matches = dbContext.Database.IsNpgsql()
            ? await QueryVectorNpgsqlAsync(tenantId, queryVector, maxResults, cancellationToken)
            : await QueryVectorInMemoryAsync(tenantId, queryVector, maxResults, cancellationToken);

        foreach (var (snapshot, score) in matches)
        {
            candidates[snapshot.CampaignId] = (snapshot, score);
        }
    }

    private async Task<List<(CampaignSnapshot Snapshot, double Score)>> QueryVectorNpgsqlAsync(
        Guid tenantId,
        Vector queryVector,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.CampaignSnapshots
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Embedding != null)
            .Select(s => new { Snapshot = s, Distance = s.Embedding!.CosineDistance(queryVector) })
            .OrderBy(x => x.Distance)
            .Take(maxResults)
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => (r.Snapshot, 1.0 - r.Distance))];
    }

    private async Task<List<(CampaignSnapshot Snapshot, double Score)>> QueryVectorInMemoryAsync(
        Guid tenantId,
        Vector queryVector,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var snapshots = await dbContext.CampaignSnapshots
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Embedding != null)
            .ToListAsync(cancellationToken);

        var queryArr = queryVector.ToArray();
        return [.. snapshots
            .Select(s => (Snapshot: s, Score: DeterministicEmbeddingHelper.ComputeCosineSimilarity(queryArr, s.Embedding!.ToArray())))
            .OrderByDescending(x => x.Score)
            .Take(maxResults)];
    }

    private async Task AddKeywordCandidatesAsync(
        Dictionary<Guid, (CampaignSnapshot Snapshot, double Score)> candidates,
        Guid tenantId,
        List<string> tokens,
        Vector? queryVector,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var matches = dbContext.Database.IsNpgsql()
            ? await QueryKeywordMatchesNpgsqlAsync(tenantId, tokens, maxResults, cancellationToken)
            : await QueryKeywordMatchesInMemoryAsync(tenantId, tokens, maxResults, cancellationToken);

        MergeKeywordMatches(candidates, matches, queryVector);
    }

    private async Task<List<CampaignSnapshot>> QueryKeywordMatchesNpgsqlAsync(
        Guid tenantId,
        List<string> tokens,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var p0 = $"%{tokens[0]}%";
        var p1 = tokens.Count > 1 ? $"%{tokens[1]}%" : p0;
        var p2 = tokens.Count > 2 ? $"%{tokens[2]}%" : p0;

        var linkCampaignIds = await dbContext.CampaignLinks
            .AsNoTracking()
            .Where(l => l.TenantId == tenantId && (
                EF.Functions.ILike(l.OriginalUrl, p0)
                || EF.Functions.ILike(l.OriginalUrl, p1)
                || EF.Functions.ILike(l.OriginalUrl, p2)))
            .Select(l => l.CampaignId)
            .Distinct()
            .Take(maxResults)
            .ToListAsync(cancellationToken);

        return await dbContext.CampaignSnapshots
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId && (
                linkCampaignIds.Contains(s.CampaignId)
                || EF.Functions.ILike(s.CampaignName, p0) || EF.Functions.ILike(s.Subject, p0)
                || EF.Functions.ILike(s.CampaignName, p1) || EF.Functions.ILike(s.Subject, p1)
                || EF.Functions.ILike(s.CampaignName, p2) || EF.Functions.ILike(s.Subject, p2)))
            .OrderByDescending(s => s.CreatedAt)
            .Take(maxResults)
            .ToListAsync(cancellationToken);
    }

    private async Task<List<CampaignSnapshot>> QueryKeywordMatchesInMemoryAsync(
        Guid tenantId,
        List<string> tokens,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var links = await dbContext.CampaignLinks
            .AsNoTracking()
            .Where(l => l.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var linkCampaignIds = links
            .Where(l => ContainsAnyToken(l.OriginalUrl, tokens))
            .Select(l => l.CampaignId)
            .ToHashSet();

        var snapshots = await dbContext.CampaignSnapshots
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        return [.. snapshots
            .Where(s => linkCampaignIds.Contains(s.CampaignId)
                || ContainsAnyToken(s.CampaignName, tokens)
                || ContainsAnyToken(s.Subject, tokens))
            .OrderByDescending(s => s.CreatedAt)
            .Take(maxResults)];
    }

    private async Task AddRecentFallbackAsync(
        Dictionary<Guid, (CampaignSnapshot Snapshot, double Score)> candidates,
        Guid tenantId,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var recent = await dbContext.CampaignSnapshots
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .OrderByDescending(s => s.CreatedAt)
            .Take(maxResults)
            .ToListAsync(cancellationToken);

        foreach (var snapshot in recent)
        {
            candidates.TryAdd(snapshot.CampaignId, (snapshot, 0.0));
        }
    }

    private async Task<SearchCampaignTargetsResponse> BuildResponseAsync(
        Guid tenantId,
        List<(CampaignSnapshot Snapshot, double Score)> selected,
        CancellationToken cancellationToken)
    {
        SearchCampaignTargetsResponse response = new();
        if (selected.Count == 0)
        {
            return response;
        }

        var matchedCampaignIds = selected.ConvertAll(x => x.Snapshot.CampaignId);
        var links = await dbContext.CampaignLinks
            .AsNoTracking()
            .Where(l => l.TenantId == tenantId && matchedCampaignIds.Contains(l.CampaignId))
            .OrderBy(l => l.Position)
            .ToListAsync(cancellationToken);

        var linksByCampaign = links
            .GroupBy(l => l.CampaignId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var (snapshot, score) in selected)
        {
            response.Campaigns.Add(MapMatch(snapshot, score, linksByCampaign));
        }

        return response;
    }

    private static CampaignTargetMatch MapMatch(
        CampaignSnapshot snapshot,
        double score,
        Dictionary<Guid, List<CampaignLink>> linksByCampaign)
    {
        CampaignTargetMatch match = new()
        {
            CampaignId = snapshot.CampaignId.ToString(),
            CampaignName = snapshot.CampaignName,
            Subject = snapshot.Subject,
            CreatedAtUtc = snapshot.CreatedAt.UtcDateTime.ToString("O"),
            SimilarityScore = score
        };

        if (linksByCampaign.TryGetValue(snapshot.CampaignId, out var links))
        {
            foreach (var link in links)
            {
                match.Links.Add(new CampaignLinkTarget
                {
                    LinkId = link.Id.ToString(),
                    OriginalUrl = link.OriginalUrl,
                    Position = link.Position
                });
            }
        }

        return match;
    }

    private static void MergeKeywordMatches(
        Dictionary<Guid, (CampaignSnapshot Snapshot, double Score)> candidates,
        List<CampaignSnapshot> matches,
        Vector? queryVector)
    {
        var queryArr = queryVector?.ToArray();
        foreach (var snapshot in matches)
        {
            if (candidates.TryGetValue(snapshot.CampaignId, out var existing))
            {
                candidates[snapshot.CampaignId] = (existing.Snapshot, Math.Max(existing.Score, KeywordBoostFloor));
                continue;
            }

            var vectorSim = queryArr is not null && snapshot.Embedding is not null
                ? DeterministicEmbeddingHelper.ComputeCosineSimilarity(queryArr, snapshot.Embedding.ToArray())
                : 0.0;
            candidates[snapshot.CampaignId] = (snapshot, Math.Max(vectorSim, KeywordBoostFloor));
        }
    }

    private static List<string> ExtractSearchTokens(string? promptText)
    {
        if (string.IsNullOrWhiteSpace(promptText))
        {
            return [];
        }

        List<string> tokens = [];
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        var normalized = DeterministicEmbeddingHelper.NormalizeHeaderText(promptText);

        foreach (var token in normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length >= 3 && !StopTokens.Contains(token) && seen.Add(token))
            {
                tokens.Add(token);
                if (tokens.Count == 3)
                {
                    break;
                }
            }
        }

        return tokens;
    }

    private static bool ContainsAnyToken(string value, List<string> tokens) =>
        tokens.Exists(t => value.Contains(t, StringComparison.OrdinalIgnoreCase));
}
