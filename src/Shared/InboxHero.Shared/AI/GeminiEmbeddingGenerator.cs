using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InboxHero.Shared.AI;

public sealed class GeminiEmbeddingGenerator(
    HttpClient httpClient,
    IOptions<GeminiOptions> options,
    ILogger<GeminiEmbeddingGenerator> logger) : IEmbeddingGenerator<string, Embedding<float>>
{
#pragma warning disable S1075 // External Google Gemini API base endpoint URL
    private const string GeminiBaseUrl = "https://generativelanguage.googleapis.com/v1beta/models";
#pragma warning restore S1075

    private readonly GeminiOptions _options = options.Value;
    private readonly EmbeddingGeneratorMetadata _metadata = new(
        "GoogleGemini",
        new Uri(GeminiBaseUrl),
        options.Value.EmbeddingModel,
        options.Value.EmbeddingDimensions);

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var inputs = values.ToList();
        var results = new GeneratedEmbeddings<Embedding<float>>(inputs.Count);
        var dimensions = _options.EmbeddingDimensions > 0
            ? _options.EmbeddingDimensions
            : DeterministicEmbeddingHelper.DefaultDimensions;

        foreach (var value in inputs)
        {
            if (string.IsNullOrWhiteSpace(_options.ApiKey))
            {
                results.Add(new Embedding<float>(DeterministicEmbeddingHelper.GenerateDeterministicVector(value, dimensions)));
                continue;
            }

            try
            {
                var vector = await CallGeminiEmbedAsync(value, dimensions, cancellationToken);
                results.Add(new Embedding<float>(vector));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Gemini embedContent failed; falling back to local deterministic embedding.");
                results.Add(new Embedding<float>(DeterministicEmbeddingHelper.GenerateDeterministicVector(value, dimensions)));
            }
        }

        return results;
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        if (serviceKey is not null)
        {
            return null;
        }

        if (serviceType == typeof(EmbeddingGeneratorMetadata))
        {
            return _metadata;
        }

        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
        // HttpClient lifetime is managed by IHttpClientFactory.
    }

    private async Task<float[]> CallGeminiEmbedAsync(string text, int dimensions, CancellationToken cancellationToken)
    {
        var model = string.IsNullOrWhiteSpace(_options.EmbeddingModel) ? "text-embedding-004" : _options.EmbeddingModel;
        var url = $"{GeminiBaseUrl}/{Uri.EscapeDataString(model)}:embedContent";

        var payload = new
        {
            model = $"models/{model}",
            content = new { parts = new[] { new { text } } },
            outputDimensionality = dimensions
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("x-goog-api-key", _options.ApiKey);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var node = JsonNode.Parse(json);
        var valuesArray = node?["embedding"]?["values"]?.AsArray()
            ?? throw new InvalidOperationException("Gemini embedContent response missing embedding values.");

        var vector = new float[dimensions];
        var len = Math.Min(vector.Length, valuesArray.Count);
        for (var i = 0; i < len; i++)
        {
            vector[i] = valuesArray[i]?.GetValue<float>() ?? 0f;
        }

        DeterministicEmbeddingHelper.NormalizeInPlace(vector);
        return vector;
    }
}
