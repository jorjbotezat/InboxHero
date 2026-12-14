namespace InboxHero.Shared.AI;

/// <summary>
/// Deterministic L2-normalized character n-gram &amp; token feature-hashing vectors
/// so pgvector cosine similarity works even when Gemini:ApiKey is not configured.
/// </summary>
public static class DeterministicEmbeddingHelper
{
    public const int DefaultDimensions = 768;

    public static float[] GenerateDeterministicVector(string input, int dimensions = DefaultDimensions)
    {
        var vector = new float[dimensions];
        var normalized = NormalizeHeaderText(input);
        if (string.IsNullOrEmpty(normalized))
        {
            vector[0] = 1f;
            return vector;
        }

        AddCharacterNgrams(vector, normalized);
        foreach (var token in normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            AddHashedFeature(vector, token.AsSpan(), weight: 2.5f);
        }

        NormalizeInPlace(vector);
        return vector;
    }

    public static string NormalizeHeaderText(string header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(header.Length);
        var prevSpace = false;
        var prevWasLower = false;

        foreach (var ch in header.Trim())
        {
            if (char.IsLetterOrDigit(ch))
            {
                if (char.IsUpper(ch) && sb.Length > 0 && !prevSpace && prevWasLower)
                {
                    sb.Append(' ');
                }

                sb.Append(char.ToLowerInvariant(ch));
                prevSpace = false;
                prevWasLower = char.IsLower(ch);
            }
            else if (!prevSpace && sb.Length > 0)
            {
                sb.Append(' ');
                prevSpace = true;
                prevWasLower = false;
            }
        }

        return sb.ToString().Trim();
    }

    public static void NormalizeInPlace(float[] vector)
    {
        double sumSquares = 0;
        for (var i = 0; i < vector.Length; i++)
        {
            sumSquares += (double)vector[i] * vector[i];
        }

        if (sumSquares <= 0)
        {
            vector[0] = 1f;
            return;
        }

        var norm = (float)Math.Sqrt(sumSquares);
        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] /= norm;
        }
    }

    public static double ComputeCosineSimilarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var len = Math.Min(a.Length, b.Length);
        double dot = 0;
        double normA = 0;
        double normB = 0;

        for (var i = 0; i < len; i++)
        {
            dot += (double)a[i] * b[i];
            normA += (double)a[i] * a[i];
            normB += (double)b[i] * b[i];
        }

        return normA <= 0 || normB <= 0 ? 0.0 : dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }

    private static void AddCharacterNgrams(float[] vector, string normalized)
    {
        var padded = $"^{normalized}$";
        for (var n = 2; n <= 4; n++)
        {
            if (padded.Length < n)
            {
                continue;
            }

            for (var i = 0; i <= padded.Length - n; i++)
            {
                AddHashedFeature(vector, padded.AsSpan(i, n), weight: n == 3 ? 1.5f : 1.0f);
            }
        }
    }

    private static void AddHashedFeature(float[] vector, ReadOnlySpan<char> feature, float weight)
    {
        Span<byte> bytes = stackalloc byte[Encoding.UTF8.GetByteCount(feature)];
        Encoding.UTF8.GetBytes(feature, bytes);
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(bytes, hash);

        var idx = BitConverter.ToUInt32(hash[..4]) % (uint)vector.Length;
        var sign = (hash[4] & 1) == 0 ? 1f : -1f;
        vector[idx] += sign * weight;
    }
}
