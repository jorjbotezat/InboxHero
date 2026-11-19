using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class GeminiOptions
{
    public const string SectionName = "Gemini";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gemini-2.5-flash";
    public string EmbeddingModel { get; set; } = "text-embedding-004";
}

public sealed class GeminiAiService(
    HttpClient httpClient,
    IOptions<GeminiOptions> options,
    ILogger<GeminiAiService> logger)
    : IChatClient, IEmbeddingGenerator<string, Embedding<float>>
{
    private const string GeminiBaseUrl = "https://generativelanguage.googleapis.com/v1beta/models";

    private readonly GeminiOptions _options = options.Value;
    private readonly ChatClientMetadata _chatMetadata = new("GoogleGemini", new Uri(GeminiBaseUrl), options.Value.Model);
    private readonly EmbeddingGeneratorMetadata _embeddingMetadata = new("GoogleGemini", new Uri(GeminiBaseUrl), options.Value.EmbeddingModel, CsvColumnVectorDbContext.EmbeddingDimensions);

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            throw new InvalidOperationException("Gemini API key is not configured.");
        }

        var model = string.IsNullOrWhiteSpace(_options.Model) ? "gemini-2.5-flash" : _options.Model;
        var url = $"{GeminiBaseUrl}/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(_options.ApiKey)}";
        var payload = BuildGenerateContentPayload(messages, options);

        using var response = await httpClient.PostAsJsonAsync(url, payload, cancellationToken);
        var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Gemini generateContent failed with {StatusCode}: {Body}", response.StatusCode, responseJson);
            response.EnsureSuccessStatusCode();
        }

        var candidateText = ExtractCandidateText(responseJson);
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, candidateText)) { ModelId = model };
    }

    private static Dictionary<string, object> BuildGenerateContentPayload(IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        var systemParts = new List<object>();
        var contents = new List<object>();

        foreach (var message in messages)
        {
            var text = message.Text ?? string.Empty;
            if (message.Role == ChatRole.System)
            {
                systemParts.Add(new { text });
            }
            else
            {
                contents.Add(new { role = message.Role == ChatRole.Assistant ? "model" : "user", parts = new[] { new { text } } });
            }
        }

        var payload = new Dictionary<string, object>
        {
            ["contents"] = contents,
            ["generationConfig"] = new { temperature = options?.Temperature ?? 0.1f, responseMimeType = "application/json" }
        };

        if (systemParts.Count > 0)
        {
            payload["systemInstruction"] = new { parts = systemParts };
        }

        return payload;
    }

    private static string ExtractCandidateText(string responseJson)
    {
        var node = JsonNode.Parse(responseJson);
        return node?["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.GetValue<string>()
            ?? throw new InvalidOperationException("Gemini response did not contain candidate text.");
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var inputs = values.ToList();
        var results = new GeneratedEmbeddings<Embedding<float>>(inputs.Count);

        foreach (var value in inputs)
        {
            if (string.IsNullOrWhiteSpace(_options.ApiKey))
            {
                results.Add(new Embedding<float>(GenerateDeterministicVector(value)));
                continue;
            }

            try
            {
                var vector = await CallGeminiEmbedAsync(value, cancellationToken);
                results.Add(new Embedding<float>(vector));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Gemini embedContent failed; falling back to local deterministic embedding.");
                results.Add(new Embedding<float>(GenerateDeterministicVector(value)));
            }
        }

        return results;
    }

    private async Task<float[]> CallGeminiEmbedAsync(string text, CancellationToken cancellationToken)
    {
        var model = string.IsNullOrWhiteSpace(_options.EmbeddingModel) ? "text-embedding-004" : _options.EmbeddingModel;
        var url = $"{GeminiBaseUrl}/{Uri.EscapeDataString(model)}:embedContent?key={Uri.EscapeDataString(_options.ApiKey)}";

        var payload = new
        {
            model = $"models/{model}",
            content = new
            {
                parts = new[] { new { text } }
            },
            outputDimensionality = CsvColumnVectorDbContext.EmbeddingDimensions
        };

        using var response = await httpClient.PostAsJsonAsync(url, payload, cancellationToken);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var node = JsonNode.Parse(json);
        var valuesArray = node?["embedding"]?["values"]?.AsArray()
            ?? throw new InvalidOperationException("Gemini embedContent response missing embedding values.");

        var vector = new float[CsvColumnVectorDbContext.EmbeddingDimensions];
        var len = Math.Min(vector.Length, valuesArray.Count);
        for (var i = 0; i < len; i++)
        {
            vector[i] = valuesArray[i]?.GetValue<float>() ?? 0f;
        }

        NormalizeInPlace(vector);
        return vector;
    }

    /// <summary>
    /// Generates a deterministic 768-dimensional L2-normalized character n-gram & token feature-hashing vector
    /// so pgvector cosine similarity works even when Gemini:ApiKey is not configured.
    /// </summary>
    public static float[] GenerateDeterministicVector(string input)
    {
        var vector = new float[CsvColumnVectorDbContext.EmbeddingDimensions];
        var normalized = NormalizeHeaderText(input);
        if (string.IsNullOrEmpty(normalized))
        {
            vector[0] = 1f;
            return vector;
        }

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

    private static void NormalizeInPlace(float[] vector)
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

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        if (serviceKey is not null)
        {
            return null;
        }

        if (serviceType == typeof(ChatClientMetadata))
        {
            return _chatMetadata;
        }

        if (serviceType == typeof(EmbeddingGeneratorMetadata))
        {
            return _embeddingMetadata;
        }

        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
        // HttpClient lifetime is managed by IHttpClientFactory.
    }
}
