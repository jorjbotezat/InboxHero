namespace InboxHero.AnalyticsService.Infrastructure.AI;

public static class CampaignTargetEmbeddingTextBuilder
{
    private static readonly char[] PathSeparators = ['/', '-', '_'];

    public static string Build(string? campaignName, string? subject, IEnumerable<string>? linkUrls = null)
    {
        List<string> parts = [];

        if (!string.IsNullOrWhiteSpace(campaignName))
        {
            parts.Add(campaignName.Trim());
        }

        if (!string.IsNullOrWhiteSpace(subject))
        {
            parts.Add(subject.Trim());
        }

        if (linkUrls is not null)
        {
            AppendCleanedLinks(parts, linkUrls);
        }

        return string.Join(' ', parts);
    }

    public static async Task<Vector> GenerateSafeVectorAsync(
        IEmbeddingGenerator<string, Embedding<float>>? embeddingGenerator,
        string text,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (embeddingGenerator is not null)
        {
            try
            {
                var generated = await embeddingGenerator.GenerateAsync([text], cancellationToken: cancellationToken);
                if (generated.Count > 0 && generated[0].Vector.Length == DeterministicEmbeddingHelper.DefaultDimensions)
                {
                    return new Vector(generated[0].Vector.ToArray());
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Campaign target embedding generation failed; falling back to deterministic vector.");
            }
        }

        return new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector(text));
    }

    private static void AppendCleanedLinks(List<string> parts, IEnumerable<string> linkUrls)
    {
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase)];

        foreach (var rawUrl in linkUrls)
        {
            var cleaned = CleanUrl(rawUrl);
            if (!string.IsNullOrEmpty(cleaned) && seen.Add(cleaned))
            {
                parts.Add(cleaned);
            }
        }
    }

    private static string? CleanUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)
            || !Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)
            || string.IsNullOrWhiteSpace(uri.Host))
        {
            return null;
        }

        var path = uri.AbsolutePath.Trim('/');
        if (string.IsNullOrEmpty(path))
        {
            return uri.Host;
        }

        var pathTokens = string.Join(' ', path.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrEmpty(pathTokens) ? uri.Host : $"{uri.Host} {pathTokens}";
    }
}
