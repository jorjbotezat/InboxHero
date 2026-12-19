namespace InboxHero.Shared.Tests.AI;

public sealed class GeminiEmbeddingGeneratorTests
{
    [Fact]
    public async Task GenerateAsync_HappyPathAndMultiInput_SendsExpectedRequestAndNormalizesVectors()
    {
        var capturedUrls = new List<string>();
        var capturedKeys = new List<string?>();
        var capturedBodies = new List<string>();

        using var handler = new StubHttpMessageHandler(async req =>
        {
            capturedUrls.Add(req.RequestUri!.ToString());
            capturedKeys.Add(req.Headers.TryGetValues("x-goog-api-key", out var vals) ? vals.FirstOrDefault() : null);
            capturedBodies.Add(req.Content is not null ? await req.Content.ReadAsStringAsync(TestContext.Current.CancellationToken) : string.Empty);

            const string json = """{"embedding":{"values":[3.0,4.0]}}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler);
        using var generator = new GeminiEmbeddingGenerator(
            httpClient,
            Options.Create(new GeminiOptions
            {
                ApiKey = "test-embed-key",
                EmbeddingModel = "text-embedding-004",
                EmbeddingDimensions = 4
            }),
            NullLogger<GeminiEmbeddingGenerator>.Instance);

        var embeddings = await generator.GenerateAsync(
            ["first input", "second input"],
            cancellationToken: TestContext.Current.CancellationToken);

        embeddings.Should().HaveCount(2);
        embeddings[0].Vector.Span[0].Should().BeApproximately(0.6f, 0.0001f);
        embeddings[0].Vector.Span[1].Should().BeApproximately(0.8f, 0.0001f);
        embeddings[0].Vector.Span[2].Should().Be(0f);
        embeddings[0].Vector.Span[3].Should().Be(0f);
        embeddings[1].Vector.Length.Should().Be(4);

        capturedUrls.Should().HaveCount(2);
        capturedUrls.Should().AllBe("https://generativelanguage.googleapis.com/v1beta/models/text-embedding-004:embedContent");
        capturedKeys.Should().AllBe("test-embed-key");
        capturedBodies[0].Should().Contain("\"first input\"");
        capturedBodies[1].Should().Contain("\"second input\"");
        capturedBodies[0].Should().Contain("\"outputDimensionality\":4");
    }

    [Fact]
    public async Task GenerateAsync_WhenEmbeddingModelBlankAndDimensionsZero_UsesDefaultModelAndDimensions()
    {
        string? capturedUrl = null;
        string? capturedBody = null;

        using var handler = new StubHttpMessageHandler(async req =>
        {
            capturedUrl = req.RequestUri!.ToString();
            capturedBody = await req.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"embedding":{"values":[1.0,0.0]}}""", Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler);
        using var generator = new GeminiEmbeddingGenerator(
            httpClient,
            Options.Create(new GeminiOptions
            {
                ApiKey = "test-embed-key",
                EmbeddingModel = " ",
                EmbeddingDimensions = 0
            }),
            NullLogger<GeminiEmbeddingGenerator>.Instance);

        var embeddings = await generator.GenerateAsync(["hello"], cancellationToken: TestContext.Current.CancellationToken);

        capturedUrl.Should().Be("https://generativelanguage.googleapis.com/v1beta/models/text-embedding-004:embedContent");
        capturedBody.Should().Contain($"\"outputDimensionality\":{DeterministicEmbeddingHelper.DefaultDimensions}");
        embeddings.Should().ContainSingle();
        embeddings[0].Vector.Length.Should().Be(DeterministicEmbeddingHelper.DefaultDimensions);
    }

    [Fact]
    public async Task GenerateAsync_WhenApiKeyMissing_UsesDeterministicFallbackWithoutHttpCalls()
    {
        var httpCalled = false;
        using var handler = new StubHttpMessageHandler(_ =>
        {
            httpCalled = true;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        using var httpClient = new HttpClient(handler);
        using var generator = new GeminiEmbeddingGenerator(
            httpClient,
            Options.Create(new GeminiOptions { ApiKey = "", EmbeddingDimensions = 8 }),
            NullLogger<GeminiEmbeddingGenerator>.Instance);

        var embeddings = await generator.GenerateAsync(["email", "campaign"], cancellationToken: TestContext.Current.CancellationToken);

        httpCalled.Should().BeFalse();
        embeddings.Should().HaveCount(2);
        embeddings[0].Vector.ToArray().Should().BeEquivalentTo(
            DeterministicEmbeddingHelper.GenerateDeterministicVector("email", 8));
        embeddings[1].Vector.ToArray().Should().BeEquivalentTo(
            DeterministicEmbeddingHelper.GenerateDeterministicVector("campaign", 8));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, """{"error":"boom"}""")]
    [InlineData(HttpStatusCode.OK, """{"embedding":{}}""")]
    public async Task GenerateAsync_WhenApiFailsOrMissingEmbeddingValues_FallsBackToDeterministicVector(
        HttpStatusCode statusCode,
        string responseJson)
    {
        using var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
        });

        using var httpClient = new HttpClient(handler);
        using var generator = new GeminiEmbeddingGenerator(
            httpClient,
            Options.Create(new GeminiOptions { ApiKey = "test-key", EmbeddingDimensions = 8 }),
            NullLogger<GeminiEmbeddingGenerator>.Instance);

        var embeddings = await generator.GenerateAsync(["fallback-text"], cancellationToken: TestContext.Current.CancellationToken);

        embeddings.Should().ContainSingle();
        embeddings[0].Vector.ToArray().Should().BeEquivalentTo(
            DeterministicEmbeddingHelper.GenerateDeterministicVector("fallback-text", 8));
    }

    [Fact]
    public async Task GenerateAsync_WhenCancelled_PropagatesOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        using var handler = new StubHttpMessageHandler(_ =>
            Task.FromException<HttpResponseMessage>(new OperationCanceledException(cts.Token)));
        using var httpClient = new HttpClient(handler);
        using var generator = new GeminiEmbeddingGenerator(
            httpClient,
            Options.Create(new GeminiOptions { ApiKey = "test-key" }),
            NullLogger<GeminiEmbeddingGenerator>.Instance);

        var act = () => generator.GenerateAsync(["cancelled"], cancellationToken: cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void GetServiceAndDispose_ReturnExpectedMetadataAndInstances()
    {
        using var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var httpClient = new HttpClient(handler);
        using var generator = new GeminiEmbeddingGenerator(
            httpClient,
            Options.Create(new GeminiOptions
            {
                EmbeddingModel = "custom-embed",
                EmbeddingDimensions = 256
            }),
            NullLogger<GeminiEmbeddingGenerator>.Instance);

        var metadata = generator.GetService<EmbeddingGeneratorMetadata>();
        metadata.Should().NotBeNull();
        metadata.ProviderName.Should().Be("GoogleGemini");
        metadata.DefaultModelId.Should().Be("custom-embed");
        metadata.DefaultModelDimensions.Should().Be(256);

        generator.GetService(typeof(GeminiEmbeddingGenerator)).Should().BeSameAs(generator);
        generator.GetService(typeof(IEmbeddingGenerator<string, Embedding<float>>)).Should().BeSameAs(generator);
        generator.GetService(typeof(EmbeddingGeneratorMetadata), serviceKey: "non-null").Should().BeNull();
        generator.GetService(typeof(string)).Should().BeNull();

        generator.Dispose();
        httpClient.BaseAddress.Should().BeNull();
    }

    [Fact]
    public void AddGeminiAi_RegistersChatClientEmbeddingGeneratorAndOptions()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gemini:ApiKey"] = "configured-key",
                ["Gemini:Model"] = "gemini-3.8-flash",
                ["Gemini:EmbeddingModel"] = "text-embedding-004",
                ["Gemini:EmbeddingDimensions"] = "512",
                ["Gemini:RequestTimeoutSeconds"] = "25"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGeminiAi(config);

        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<GeminiOptions>>().Value;
        options.ApiKey.Should().Be("configured-key");
        options.Model.Should().Be("gemini-3.8-flash");
        options.EmbeddingModel.Should().Be("text-embedding-004");
        options.EmbeddingDimensions.Should().Be(512);
        options.RequestTimeoutSeconds.Should().Be(25);

        using var chatClient = provider.GetRequiredService<IChatClient>();
        chatClient.Should().BeOfType<GeminiChatClient>();

        using var embeddingGenerator = provider.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>();
        embeddingGenerator.Should().BeOfType<GeminiEmbeddingGenerator>();
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            : this(req => Task.FromResult(responder(req)))
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            responder(request);
    }
}
