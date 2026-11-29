using System.Net;
using System.Text;
using FluentAssertions;
using InboxHero.Shared.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace InboxHero.Shared.Tests.AI;

public sealed class GeminiChatClientTests
{
    [Fact]
    public async Task GetResponseAsync_WhenApiKeyMissing_ThrowsInvalidOperationException()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        var client = new GeminiChatClient(
            httpClient,
            Options.Create(new GeminiOptions { ApiKey = "" }),
            NullLogger<GeminiChatClient>.Instance);

        var act = () => client.GetResponseAsync([new ChatMessage(ChatRole.User, "Hello")]);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*API key*");
    }

    [Fact]
    public async Task GetResponseAsync_SendsApiKeyInHeaderAndExtractsCandidateText()
    {
        string? capturedBody = null;
        string? capturedUrl = null;
        string? capturedApiKeyHeader = null;
        using var handler = new StubHttpMessageHandler(async req =>
        {
            capturedUrl = req.RequestUri?.ToString();
            capturedApiKeyHeader = req.Headers.TryGetValues("x-goog-api-key", out var values) ? values.FirstOrDefault() : null;
            capturedBody = req.Content is not null ? await req.Content.ReadAsStringAsync() : null;
            const string json = """{"candidates":[{"content":{"parts":[{"text":"{\"verdict\":\"Strong\"}"}]}}]}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler);
        var client = new GeminiChatClient(
            httpClient,
            Options.Create(new GeminiOptions { ApiKey = "test-key", Model = "gemini-3.8-flash" }),
            NullLogger<GeminiChatClient>.Instance);

        var response = await client.GetResponseAsync([
                new ChatMessage(ChatRole.System, "Be concise"),
                new ChatMessage(ChatRole.User, "Summarize campaign")
            ], new ChatOptions { Temperature = 0.2f, ResponseFormat = ChatResponseFormat.Json }, TestContext.Current.CancellationToken);

        response.Text.Should().Be("""{"verdict":"Strong"}""");
        response.ModelId.Should().Be("gemini-3.8-flash");
        capturedUrl.Should().Contain("gemini-3.8-flash:generateContent");
        capturedUrl.Should().NotContain("key=");
        capturedApiKeyHeader.Should().Be("test-key");
        capturedBody.Should().Contain("\"systemInstruction\"");
        capturedBody.Should().Contain("\"responseMimeType\":\"application/json\"");
        capturedBody.Should().Contain("\"thinkingLevel\":\"low\"");
    }

    [Fact]
    public async Task GetResponseAsync_SkipsThoughtPartsAndReturnsAnswerPart()
    {
        using var handler = new StubHttpMessageHandler(_ =>
        {
            const string json = """{"candidates":[{"content":{"parts":[{"text":"internal reasoning","thought":true},{"text":"{\"verdict\":\"Healthy\"}"}]}}]}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler);
        var client = new GeminiChatClient(
            httpClient,
            Options.Create(new GeminiOptions { ApiKey = "test-key", Model = "gemini-3.8-flash" }),
            NullLogger<GeminiChatClient>.Instance);

        var response = await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Summarize")], cancellationToken: TestContext.Current.CancellationToken);

        response.Text.Should().Be("""{"verdict":"Healthy"}""");
    }

    [Fact]
    public async Task GetResponseAsync_WhenPrimaryReturns503_FallsBackToSecondaryModel()
    {
        var requestedUrls = new List<string>();
        using var handler = new StubHttpMessageHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            requestedUrls.Add(url);

            if (url.Contains("gemini-3.8-flash:generateContent", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent("""{"error":{"code":503,"status":"UNAVAILABLE"}}""", Encoding.UTF8, "application/json")
                };
            }

            const string okJson = """{"candidates":[{"content":{"parts":[{"text":"{\"verdict\":\"Strong\"}"}]}}]}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(okJson, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler);
        var client = new GeminiChatClient(
            httpClient,
            Options.Create(new GeminiOptions
            {
                ApiKey = "test-key",
                Model = "gemini-3.8-flash",
                FallbackModels = ["gemini-3.8-flash-lite"]
            }),
            NullLogger<GeminiChatClient>.Instance);

        var response = await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Summarize")], cancellationToken: TestContext.Current.CancellationToken);

        response.ModelId.Should().Be("gemini-3.8-flash-lite");
        response.Text.Should().Be("""{"verdict":"Strong"}""");
        requestedUrls.Should().HaveCount(2);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            => _responder = req => Task.FromResult(responder(req));

        public StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder)
            => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _responder(request);
    }
}
