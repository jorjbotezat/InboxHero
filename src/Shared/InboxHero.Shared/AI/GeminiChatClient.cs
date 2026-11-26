using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace InboxHero.Shared.AI;

public sealed class GeminiChatClient(
    HttpClient httpClient,
    IOptions<GeminiOptions> geminiOptions,
    ILogger<GeminiChatClient> logger) : IChatClient
{
#pragma warning disable S1075 // External Google Gemini API base endpoint URL
    private const string GeminiBaseUrl = "https://generativelanguage.googleapis.com/v1beta/models";
#pragma warning restore S1075

    private readonly GeminiOptions _options = geminiOptions.Value;
    private readonly ChatClientMetadata _metadata = new("GoogleGemini", new Uri(GeminiBaseUrl), geminiOptions.Value.Model);

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            throw new InvalidOperationException("Gemini API key is not configured.");
        }

        var messageList = messages as IList<ChatMessage> ?? [.. messages];
        var modelsToTry = GetCandidateModels();

        for (var i = 0; i < modelsToTry.Count; i++)
        {
            var model = modelsToTry[i];
            var isLast = i == modelsToTry.Count - 1;
            var result = await TryGenerateWithModelAsync(model, messageList, options, isLast, cancellationToken);
            if (result is not null)
            {
                return result;
            }

            logger.LogInformation("Falling back from Gemini model {Model} to {NextModel}.", model, modelsToTry[i + 1]);
        }

        throw new InvalidOperationException("All configured Gemini models failed.");
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        if (serviceKey is not null)
        {
            return null;
        }

        if (serviceType == typeof(ChatClientMetadata))
        {
            return _metadata;
        }

        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
        // HttpClient lifetime is managed by IHttpClientFactory.
    }

    private async Task<ChatResponse?> TryGenerateWithModelAsync(
        string model,
        IList<ChatMessage> messages,
        ChatOptions? chatOptions,
        bool isLast,
        CancellationToken cancellationToken)
    {
        try
        {
            var (statusCode, responseJson) = await SendGenerateContentAsync(model, messages, chatOptions, cancellationToken);
            if ((int)statusCode >= 200 && (int)statusCode < 300)
            {
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, ExtractCandidateText(responseJson)))
                {
                    ModelId = model
                };
            }

            logger.LogWarning("Gemini generateContent for {Model} failed with {StatusCode}: {Body}", model, statusCode, responseJson);
            if (!isLast && IsFallbackEligible(statusCode))
            {
                return null;
            }

            throw new HttpRequestException(
                $"Response status code does not indicate success: {(int)statusCode} ({statusCode}).",
                inner: null,
                statusCode);
        }
        catch (Exception ex) when (!isLast && ex is TimeoutRejectedException or BrokenCircuitException or HttpRequestException)
        {
            logger.LogWarning(ex, "Gemini generateContent for {Model} failed transiently; trying fallback model.", model);
            return null;
        }
    }

    private List<string> GetCandidateModels()
    {
        var primary = string.IsNullOrWhiteSpace(_options.Model) ? "gemini-3.8-flash" : _options.Model.Trim();
        var models = new List<string> { primary };

        if (_options.FallbackModels is not null)
        {
            var seen = new HashSet<string>(models, StringComparer.OrdinalIgnoreCase);
            models.AddRange(_options.FallbackModels
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Select(f => f.Trim())
                .Where(seen.Add));
        }

        return models;
    }

    private async Task<(HttpStatusCode StatusCode, string Body)> SendGenerateContentAsync(
        string model,
        IList<ChatMessage> messages,
        ChatOptions? chatOptions,
        CancellationToken cancellationToken)
    {
        var url = $"{GeminiBaseUrl}/{Uri.EscapeDataString(model)}:generateContent";
        var payload = BuildGenerateContentPayload(messages, model, chatOptions);

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("x-goog-api-key", _options.ApiKey);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return (response.StatusCode, body);
    }

    private static bool IsFallbackEligible(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.ServiceUnavailable
            or HttpStatusCode.TooManyRequests
            or HttpStatusCode.NotFound;

    private static Dictionary<string, object> BuildGenerateContentPayload(
        IEnumerable<ChatMessage> messages,
        string model,
        ChatOptions? chatOptions)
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
            ["generationConfig"] = BuildGenerationConfig(model, chatOptions)
        };

        if (systemParts.Count > 0)
        {
            payload["systemInstruction"] = new { parts = systemParts };
        }

        return payload;
    }

    private static Dictionary<string, object> BuildGenerationConfig(string model, ChatOptions? chatOptions)
    {
        var config = new Dictionary<string, object>
        {
            ["temperature"] = chatOptions?.Temperature ?? 0.1f,
            ["maxOutputTokens"] = chatOptions?.MaxOutputTokens ?? 2048
        };

        if (model.StartsWith("gemini-3", StringComparison.OrdinalIgnoreCase) ||
            model.StartsWith("gemini-4", StringComparison.OrdinalIgnoreCase))
        {
            config["thinkingConfig"] = new { thinkingLevel = "low" };
        }

        if (chatOptions?.ResponseFormat is null or ChatResponseFormatJson)
        {
            config["responseMimeType"] = "application/json";
        }
        else if (chatOptions.ResponseFormat is ChatResponseFormatText)
        {
            config["responseMimeType"] = "text/plain";
        }

        return config;
    }

    private static string ExtractCandidateText(string responseJson)
    {
        var node = JsonNode.Parse(responseJson);
        var parts = node?["candidates"]?[0]?["content"]?["parts"]?.AsArray();
        if (parts is null || parts.Count == 0)
        {
            throw new InvalidOperationException("Gemini response did not contain candidate text.");
        }

        foreach (var part in parts)
        {
            if (part?["thought"]?.GetValue<bool>() == true)
            {
                continue;
            }

            var text = part?["text"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        throw new InvalidOperationException("Gemini response did not contain non-thought candidate text.");
    }
}
