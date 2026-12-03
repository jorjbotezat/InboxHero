namespace InboxHero.SegmentationService.Tests.Features.Segments;

public sealed class GenerateCriteriaCommandHandlerTests
{
    private static readonly float[] SampleEmbedding = DeterministicEmbeddingHelper.GenerateDeterministicVector("VIP customers");

    [Fact]
    public async Task Handle_ValidPrompt_ReturnsValidatedCriteriaResolvedMetadataAndPreviewCount()
    {
        var tenantId = Guid.NewGuid();
        var referencedCampaignId = Guid.NewGuid();
        var unreferencedCampaignId = Guid.NewGuid();
        var linkId = Guid.NewGuid();

        var embeddingGenerator = CreateEmbeddingGenerator(SampleEmbedding);
        var memoryService = Substitute.For<ISegmentPromptMemoryService>();
        memoryService.GetFewShotExamplesAsync(tenantId, Arg.Any<Vector>(), 3, Arg.Any<CancellationToken>())
            .Returns([new SegmentPromptFewShotExample("Example", "{}", 0.9, true)]);

        var campaignTargetsClient = Substitute.For<CampaignTargets.CampaignTargetsClient>();
        SearchCampaignTargetsResponse targetsResponse = new();
        targetsResponse.Campaigns.Add(CreateCampaignMatch(referencedCampaignId, "Spring Launch", linkId, "https://inboxhero.io/offer"));
        targetsResponse.Campaigns.Add(CreateCampaignMatch(unreferencedCampaignId, "Unrelated Campaign", Guid.NewGuid(), "https://inboxhero.io/other"));
        campaignTargetsClient
            .SearchCampaignTargetsAsync(Arg.Any<SearchCampaignTargetsRequest>(), cancellationToken: Arg.Any<CancellationToken>())
            .Returns(CreateAsyncUnaryCall(targetsResponse));

        var contactSchemaClient = Substitute.For<ContactSchemaGrpc.ContactSchemaGrpcClient>();
        GetContactSchemaGrpcResponse schemaResponse = new();
        schemaResponse.Fields.Add(new CustomFieldSchemaItem { Name = "country", DisplayName = "Country", FieldType = "String" });
        contactSchemaClient
            .GetContactSchemaAsync(Arg.Any<GetContactSchemaGrpcRequest>(), cancellationToken: Arg.Any<CancellationToken>())
            .Returns(CreateAsyncUnaryCall(schemaResponse));

        var aiGenerator = Substitute.For<ISegmentCriteriaAiGenerator>();
        aiGenerator.GenerateAsync(
                "Contacts in Germany who opened Spring Launch",
                Arg.Any<IReadOnlyList<ResolvedCustomFieldItem>>(),
                Arg.Any<IReadOnlyList<SegmentAiCandidateCampaign>>(),
                Arg.Any<IReadOnlyList<SegmentPromptFewShotExample>>(),
                Arg.Any<CancellationToken>())
            .Returns(SegmentAiGenerationOutcome.Success(
                new SegmentAiDraft(
                    "German Launch Openers",
                    "Targets German contacts who opened Spring Launch.",
                    null,
                    new Criteria(
                        segmentOperation: SegmentOperation.And,
                        subCriteria:
                        [
                            new Criteria("customFields.string.country", "Germany", CriteriaOperation.Equals),
                            new Criteria("id", referencedCampaignId.ToString("N"), CriteriaOperation.HasOpenedCampaign)
                        ])),
                "gemini-3.8-flash"));

        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(tenantId, Arg.Any<Criteria>(), Arg.Any<CancellationToken>())
            .Returns(42L);

        var handler = new GenerateSegmentCriteriaCommandHandler(
            embeddingGenerator,
            memoryService,
            campaignTargetsClient,
            contactSchemaClient,
            aiGenerator,
            searchService,
            NullLogger<GenerateSegmentCriteriaCommandHandler>.Instance);

        var result = await handler.Handle(
            new GenerateSegmentCriteriaCommand(tenantId, "  Contacts in Germany who opened Spring Launch  "),
            TestContext.Current.CancellationToken);

        result.IsUnavailable.Should().BeFalse();
        result.Response.Should().NotBeNull();
        result.Response.SuggestedName.Should().Be("German Launch Openers");
        result.Response.PreviewContactCount.Should().Be(42L);
        result.Response.ModelId.Should().Be("gemini-3.8-flash");
        result.Response.ResolvedCampaigns.Should().ContainSingle(c => c.CampaignId == referencedCampaignId);
        result.Response.ResolvedCustomFields.Should().ContainSingle(f => f.FieldPath == "customFields.string.country");
        result.Response.Criteria.SubCriteria![1].Value.Should().Be(referencedCampaignId.ToString("D"));
    }

    [Fact]
    public async Task Handle_WhenGrpcAndEmbeddingAndSearchFail_StillGeneratesStandardCriteriaWithGracefulFallback()
    {
        var tenantId = Guid.NewGuid();
        var embeddingGenerator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        embeddingGenerator.GenerateAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<EmbeddingGenerationOptions?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Embedding error"));

        var memoryService = Substitute.For<ISegmentPromptMemoryService>();
        memoryService.GetFewShotExamplesAsync(tenantId, Arg.Any<Vector>(), 3, Arg.Any<CancellationToken>())
            .Returns([]);

        var campaignTargetsClient = Substitute.For<CampaignTargets.CampaignTargetsClient>();
        campaignTargetsClient
            .SearchCampaignTargetsAsync(Arg.Any<SearchCampaignTargetsRequest>(), cancellationToken: Arg.Any<CancellationToken>())
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "Analytics unavailable")));

        var contactSchemaClient = Substitute.For<ContactSchemaGrpc.ContactSchemaGrpcClient>();
        contactSchemaClient
            .GetContactSchemaAsync(Arg.Any<GetContactSchemaGrpcRequest>(), cancellationToken: Arg.Any<CancellationToken>())
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "Contacts unavailable")));

        var aiGenerator = Substitute.For<ISegmentCriteriaAiGenerator>();
        aiGenerator.GenerateAsync(
                "Contacts at Acme",
                Arg.Any<IReadOnlyList<ResolvedCustomFieldItem>>(),
                Arg.Any<IReadOnlyList<SegmentAiCandidateCampaign>>(),
                Arg.Any<IReadOnlyList<SegmentPromptFewShotExample>>(),
                Arg.Any<CancellationToken>())
            .Returns(SegmentAiGenerationOutcome.Success(
                new SegmentAiDraft(null, null, null, new Criteria("company", "Acme", CriteriaOperation.Equals)),
                "gemini-3.8-flash"));

        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(tenantId, Arg.Any<Criteria>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("ES offline"));

        var handler = new GenerateSegmentCriteriaCommandHandler(
            embeddingGenerator,
            memoryService,
            campaignTargetsClient,
            contactSchemaClient,
            aiGenerator,
            searchService,
            NullLogger<GenerateSegmentCriteriaCommandHandler>.Instance);

        var result = await handler.Handle(
            new GenerateSegmentCriteriaCommand(tenantId, "Contacts at Acme"),
            TestContext.Current.CancellationToken);

        result.IsUnavailable.Should().BeFalse();
        result.Response.Should().NotBeNull();
        result.Response.SuggestedName.Should().Be("Contacts at Acme");
        result.Response.PreviewContactCount.Should().Be(0L);
        result.Response.Warnings.Should().Contain(w => w.Contains("preview is temporarily unavailable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Handle_WhenAiIsUnavailable_ReturnsUnavailableResult()
    {
        var tenantId = Guid.NewGuid();
        var handler = CreateHandler(
            SegmentAiGenerationOutcome.Unavailable("Gemini API key is not configured."),
            out _);

        var result = await handler.Handle(
            new GenerateSegmentCriteriaCommand(tenantId, "Contacts at Acme"),
            TestContext.Current.CancellationToken);

        result.IsUnavailable.Should().BeTrue();
        result.UnavailableReason.Should().Contain("Gemini API key");
        result.Response.Should().BeNull();
    }

    [Fact]
    public async Task Handle_WhenAllGeneratedLeavesArePruned_ThrowsBadRequestException()
    {
        var tenantId = Guid.NewGuid();
        var handler = CreateHandler(
            SegmentAiGenerationOutcome.Success(
                new SegmentAiDraft(
                    "Bad",
                    "Invalid",
                    null,
                    new Criteria("customFields.string.hallucinated", "abc", CriteriaOperation.Equals)),
                "gemini-3.8-flash"),
            out _);

        var act = () => handler.Handle(
            new GenerateSegmentCriteriaCommand(tenantId, "Hallucinated field"),
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Handle_WhenAiReturnsFailedOutcome_ThrowsBadRequestException()
    {
        var tenantId = Guid.NewGuid();
        var handler = CreateHandler(
            SegmentAiGenerationOutcome.Failed("AI provider returned malformed JSON."),
            out _);

        var act = () => handler.Handle(
            new GenerateSegmentCriteriaCommand(tenantId, "Valid prompt"),
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*malformed JSON*");
    }

    [Theory]
    [InlineData("  ")]
    [InlineData("ab")]
    public async Task Handle_InvalidPromptLength_ThrowsBadRequestException(string prompt)
    {
        var handler = CreateHandler(SegmentAiGenerationOutcome.Unavailable("unused"), out _);

        var act = () => handler.Handle(
            new GenerateSegmentCriteriaCommand(Guid.NewGuid(), prompt),
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task EndpointHandleAsync_MapsOkAndServiceUnavailableCorrectly()
    {
        var tenantId = Guid.NewGuid();
        var sender = Substitute.For<ISender>();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var expectedResponse = new GenerateSegmentCriteriaResponse(
            new Criteria(segmentOperation: SegmentOperation.And, subCriteria: [new Criteria("company", "Acme", CriteriaOperation.Equals)]),
            "Acme",
            "Matches Acme",
            12,
            [],
            [],
            [],
            "gemini-3.8-flash");

        sender.Send(Arg.Is<GenerateSegmentCriteriaCommand>(c => c.Prompt == "Acme"), Arg.Any<CancellationToken>())
            .Returns(GenerateSegmentCriteriaResult.Success(expectedResponse));

        sender.Send(Arg.Is<GenerateSegmentCriteriaCommand>(c => c.Prompt == "Down"), Arg.Any<CancellationToken>())
            .Returns(GenerateSegmentCriteriaResult.Unavailable("No key"));

        var okResult = await GenerateCriteriaEndpoint.HandleAsync(
            new GenerateSegmentCriteriaRequest("Acme"),
            sender,
            tenantContext,
            TestContext.Current.CancellationToken);

        okResult.Result.Should().BeOfType<Ok<GenerateSegmentCriteriaResponse>>()
            .Which.Value.Should().BeSameAs(expectedResponse);

        var problemResult = await GenerateCriteriaEndpoint.HandleAsync(
            new GenerateSegmentCriteriaRequest("Down"),
            sender,
            tenantContext,
            TestContext.Current.CancellationToken);

        problemResult.Result.Should().BeOfType<ProblemHttpResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
    }

    private static GenerateSegmentCriteriaCommandHandler CreateHandler(
        SegmentAiGenerationOutcome outcome,
        out ISegmentSearchService searchService)
    {
        var embeddingGenerator = CreateEmbeddingGenerator(SampleEmbedding);
        var memoryService = Substitute.For<ISegmentPromptMemoryService>();
        memoryService.GetFewShotExamplesAsync(Arg.Any<Guid>(), Arg.Any<Vector>(), 3, Arg.Any<CancellationToken>())
            .Returns([]);

        var campaignTargetsClient = Substitute.For<CampaignTargets.CampaignTargetsClient>();
        campaignTargetsClient
            .SearchCampaignTargetsAsync(Arg.Any<SearchCampaignTargetsRequest>(), cancellationToken: Arg.Any<CancellationToken>())
            .Returns(CreateAsyncUnaryCall(new SearchCampaignTargetsResponse()));

        var contactSchemaClient = Substitute.For<ContactSchemaGrpc.ContactSchemaGrpcClient>();
        contactSchemaClient
            .GetContactSchemaAsync(Arg.Any<GetContactSchemaGrpcRequest>(), cancellationToken: Arg.Any<CancellationToken>())
            .Returns(CreateAsyncUnaryCall(new GetContactSchemaGrpcResponse()));

        var aiGenerator = Substitute.For<ISegmentCriteriaAiGenerator>();
        aiGenerator.GenerateAsync(
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<ResolvedCustomFieldItem>>(),
                Arg.Any<IReadOnlyList<SegmentAiCandidateCampaign>>(),
                Arg.Any<IReadOnlyList<SegmentPromptFewShotExample>>(),
                Arg.Any<CancellationToken>())
            .Returns(outcome);

        searchService = Substitute.For<ISegmentSearchService>();
        return new GenerateSegmentCriteriaCommandHandler(
            embeddingGenerator,
            memoryService,
            campaignTargetsClient,
            contactSchemaClient,
            aiGenerator,
            searchService,
            NullLogger<GenerateSegmentCriteriaCommandHandler>.Instance);
    }

    private static IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(float[] vector)
    {
        GeneratedEmbeddings<Embedding<float>> embeddings = [new Embedding<float>(vector)];
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(embeddings);
        return generator;
    }

    private static CampaignTargetMatch CreateCampaignMatch(Guid campaignId, string name, Guid linkId, string url)
    {
        CampaignTargetMatch match = new()
        {
            CampaignId = campaignId.ToString("D"),
            CampaignName = name,
            Subject = $"{name} Subject"
        };
        match.Links.Add(new CampaignLinkTarget
        {
            LinkId = linkId.ToString("D"),
            OriginalUrl = url,
            Position = 0
        });
        return match;
    }

    private static AsyncUnaryCall<T> CreateAsyncUnaryCall<T>(T response) =>
        new(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => [],
            () => { });
}
