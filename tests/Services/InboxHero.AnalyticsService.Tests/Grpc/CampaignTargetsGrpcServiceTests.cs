namespace InboxHero.AnalyticsService.Tests.Grpc;

public sealed class CampaignTargetsGrpcServiceTests
{
    private static AnalyticsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AnalyticsDbContext(options);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task SearchCampaignTargets_InvalidOrEmptyTenantId_ThrowsRpcInvalidArgument(string tenantId)
    {
        await using var db = CreateDbContext();
        var service = new CampaignTargetsGrpcService(db);

        var request = new SearchCampaignTargetsRequest
        {
            TenantId = tenantId,
            PromptText = "pricing"
        };

        Func<Task> act = () => service.SearchCampaignTargets(request, new TestServerCallContext());

        var ex = await act.Should().ThrowAsync<RpcException>();
        ex.Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task SearchCampaignTargets_StrictMultiTenantIsolation_NeverReturnsOtherTenantCampaignsOrLinks()
    {
        await using var db = CreateDbContext();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var campaignA = Guid.NewGuid();
        var campaignB = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        db.CampaignSnapshots.AddRange(
            CreateSnapshot(tenantA, campaignA, "Tenant A Campaign", "Pricing Update", now),
            CreateSnapshot(tenantB, campaignB, "Tenant B Secret Pricing", "Pricing Secret", now));

        db.CampaignLinks.AddRange(
            new CampaignLink(Guid.NewGuid(), tenantA, campaignA, "https://acme.com/pricing", 0),
            new CampaignLink(Guid.NewGuid(), tenantB, campaignA, "https://evil-tenant-b.com/leak", 1),
            new CampaignLink(Guid.NewGuid(), tenantB, campaignB, "https://acme.com/pricing", 0));

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = new CampaignTargetsGrpcService(db);
        var response = await service.SearchCampaignTargets(
            new SearchCampaignTargetsRequest
            {
                TenantId = tenantA.ToString(),
                PromptText = "https://acme.com/pricing",
                MaxResults = 10
            },
            new TestServerCallContext());

        response.Campaigns.Should().ContainSingle();
        response.Campaigns[0].CampaignId.Should().Be(campaignA.ToString());
        response.Campaigns[0].Links.Should().ContainSingle()
            .Which.OriginalUrl.Should().Be("https://acme.com/pricing");
    }

    [Fact]
    public async Task SearchCampaignTargets_MatchesByLinkUrlNameAndSubject_AndOrdersLinksByPosition()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var pricingCampaignId = Guid.NewGuid();
        var unrelatedCampaignId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        db.CampaignSnapshots.AddRange(
            CreateSnapshot(tenantId, unrelatedCampaignId, "Weekly Newsletter", "Product News", now.AddHours(-1)),
            CreateSnapshot(tenantId, pricingCampaignId, "Q4 Enterprise Outreach", "Special Offer", now.AddHours(-2)));

        var link2 = new CampaignLink(Guid.NewGuid(), tenantId, pricingCampaignId, "https://acme.com/demo", 2);
        var link0 = new CampaignLink(Guid.NewGuid(), tenantId, pricingCampaignId, "https://acme.com/pricing", 0);
        var link1 = new CampaignLink(Guid.NewGuid(), tenantId, pricingCampaignId, "https://acme.com/faq", 1);
        db.CampaignLinks.AddRange(link2, link0, link1);

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = new CampaignTargetsGrpcService(db);
        var response = await service.SearchCampaignTargets(
            new SearchCampaignTargetsRequest
            {
                TenantId = tenantId.ToString(),
                PromptText = "contacts who clicked https://acme.com/pricing",
                MaxResults = 5
            },
            new TestServerCallContext());

        response.Campaigns.Should().HaveCount(2);
        var topMatch = response.Campaigns[0];
        topMatch.CampaignId.Should().Be(pricingCampaignId.ToString());
        topMatch.SimilarityScore.Should().BeGreaterThanOrEqualTo(0.85);
        topMatch.CreatedAtUtc.Should().Be(now.AddHours(-2).UtcDateTime.ToString("O"));
        topMatch.Links.Select(l => (l.OriginalUrl, l.Position)).Should().Equal(
            ("https://acme.com/pricing", 0),
            ("https://acme.com/faq", 1),
            ("https://acme.com/demo", 2));
    }

    [Fact]
    public async Task SearchCampaignTargets_MatchesByPromptEmbeddingCosineSimilarity()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var targetCampaignId = Guid.NewGuid();
        var otherCampaignId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var targetVec = new float[DeterministicEmbeddingHelper.DefaultDimensions];
        targetVec[0] = 1f;
        var otherVec = new float[DeterministicEmbeddingHelper.DefaultDimensions];
        otherVec[1] = 1f;

        db.CampaignSnapshots.AddRange(
            CreateSnapshot(tenantId, otherCampaignId, "Unrelated", "Subj B", now, new Vector(otherVec)),
            CreateSnapshot(tenantId, targetCampaignId, "Exact Vector Match", "Subj A", now.AddMinutes(-10), new Vector(targetVec)));

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var request = new SearchCampaignTargetsRequest
        {
            TenantId = tenantId.ToString(),
            MaxResults = 2
        };
        request.PromptEmbedding.AddRange(targetVec);

        var service = new CampaignTargetsGrpcService(db);
        var response = await service.SearchCampaignTargets(request, new TestServerCallContext());

        response.Campaigns.Should().HaveCount(2);
        response.Campaigns[0].CampaignId.Should().Be(targetCampaignId.ToString());
        response.Campaigns[0].SimilarityScore.Should().BeApproximately(1.0, 0.0001);
        response.Campaigns[1].CampaignId.Should().Be(otherCampaignId.ToString());
        response.Campaigns[1].SimilarityScore.Should().BeApproximately(0.0, 0.0001);
    }

    [Fact]
    public async Task SearchCampaignTargets_ClampsMaxResults_AndDefaultsToTenWhenNonPositive()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var baseTime = DateTimeOffset.UtcNow;

        for (var i = 0; i < 30; i++)
        {
            db.CampaignSnapshots.Add(CreateSnapshot(
                tenantId,
                Guid.NewGuid(),
                $"Campaign {i}",
                $"Subject {i}",
                baseTime.AddMinutes(-i)));
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var service = new CampaignTargetsGrpcService(db);

        var defaultResponse = await service.SearchCampaignTargets(
            new SearchCampaignTargetsRequest { TenantId = tenantId.ToString(), MaxResults = 0 },
            new TestServerCallContext());
        defaultResponse.Campaigns.Should().HaveCount(10);

        var clampedResponse = await service.SearchCampaignTargets(
            new SearchCampaignTargetsRequest { TenantId = tenantId.ToString(), MaxResults = 100 },
            new TestServerCallContext());
        clampedResponse.Campaigns.Should().HaveCount(25);
    }

    [Fact]
    public async Task SearchCampaignTargets_WhenTenantHasNoCampaigns_ReturnsEmpty()
    {
        await using var db = CreateDbContext();
        var service = new CampaignTargetsGrpcService(db);

        var response = await service.SearchCampaignTargets(
            new SearchCampaignTargetsRequest
            {
                TenantId = Guid.NewGuid().ToString(),
                PromptText = "anything",
                MaxResults = 5
            },
            new TestServerCallContext());

        response.Campaigns.Should().BeEmpty();
    }

    [Fact]
    public void AnalyticsDbContext_WhenConfiguredWithNpgsqlVector_ConfiguresVectorColumnAndHnswIndex()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseNpgsql("Host=localhost;Database=analytics_model_test", npgsql => npgsql.UseVector())
            .Options;

        using var db = new AnalyticsDbContext(options);
        var entityType = db.Model.FindEntityType(typeof(CampaignSnapshot))!;
        var embeddingProp = entityType.FindProperty(nameof(CampaignSnapshot.Embedding))!;
        var hnswIndex = entityType.GetIndexes()
            .Single(i => i.GetDatabaseName() == "IX_CampaignSnapshots_Embedding");

        embeddingProp.GetColumnType().Should().Be("vector(768)");
        hnswIndex.GetMethod().Should().Be("hnsw");
    }

    private static CampaignSnapshot CreateSnapshot(
        Guid tenantId,
        Guid campaignId,
        string name,
        string subject,
        DateTimeOffset createdAt,
        Vector? embedding = null)
    {
        var vector = embedding ?? new Vector(
            DeterministicEmbeddingHelper.GenerateDeterministicVector($"{name} {subject}"));

        return new CampaignSnapshot
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CampaignId = campaignId,
            CampaignName = name,
            FromName = "InboxHero",
            FromEmail = "hello@inboxhero.io",
            Subject = subject,
            SegmentId = Guid.NewGuid(),
            SegmentName = "All",
            SegmentCriteriaJson = "{}",
            TemplateId = Guid.NewGuid(),
            HtmlTemplate = "<p>Hi</p>",
            RecipientCount = 10,
            CreatedAt = createdAt,
            Embedding = vector
        };
    }

    private sealed class TestServerCallContext : ServerCallContext
    {
        protected override string MethodCore => "SearchCampaignTargets";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override GrpcMetadata RequestHeadersCore => [];
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override GrpcMetadata ResponseTrailersCore => [];
        protected override GrpcStatus StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, []);
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotImplementedException();
        protected override Task WriteResponseHeadersAsyncCore(GrpcMetadata responseHeaders) => Task.CompletedTask;
    }
}
