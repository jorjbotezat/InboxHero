namespace InboxHero.CampaignService.Tests.Grpc;

public sealed class JourneyCampaignsGrpcServiceTests
{
    [Fact]
    public async Task CreateActivateHydrateAndArchive_LifecycleSucceeds()
    {
        var options = new DbContextOptionsBuilder<CampaignDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new CampaignDbContext(options);

        var templateClient = Substitute.For<GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient>();
        templateClient.GetHtmlEmailTemplateAsync(
                Arg.Any<GetHtmlEmailTemplateRequest>(),
                Arg.Any<Metadata?>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => new AsyncUnaryCall<GetHtmlEmailTemplateResponse>(
                Task.FromResult(new GetHtmlEmailTemplateResponse
                {
                    HtmlContent = "<html><body><a href=\"https://example.com\">Click</a></body></html>"
                }),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => [],
                () => { }));

        var redisDb = Substitute.For<IDatabase>();
        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(redisDb);

        var service = new JourneyCampaignsGrpcService(
            db, templateClient, redis, NullLogger<JourneyCampaignsGrpcService>.Instance);

        var tenantId = Guid.NewGuid();
        var journeyId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        var context = Substitute.For<ServerCallContext>();

        var created = await service.CreateOrUpdateJourneyStepCampaign(
            new CreateOrUpdateJourneyStepCampaignRequest
            {
                TenantId = tenantId.ToString(),
                JourneyId = journeyId.ToString(),
                Name = "Welcome",
                TemplateId = templateId.ToString(),
                FromName = "Acme",
                FromEmail = "hello@acme.com",
                Subject = "Welcome!"
            },
            context);

        created.CampaignId.Should().NotBeNullOrWhiteSpace();
        created.Status.Should().Be(nameof(CampaignStatus.Draft));

        var activated = await service.ActivateJourneyStepCampaign(
            new JourneyStepCampaignActionRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = created.CampaignId
            },
            context);
        activated.Status.Should().Be(nameof(CampaignStatus.Running));

        redisDb.KeyExistsAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>()).Returns(false);
        var hydrated = await service.EnsureJourneyStepCacheHydrated(
            new JourneyStepCampaignActionRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = created.CampaignId
            },
            context);
        hydrated.Hydrated.Should().BeTrue();

        redisDb.KeyExistsAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>()).Returns(true);
        var alreadyHydrated = await service.EnsureJourneyStepCacheHydrated(
            new JourneyStepCampaignActionRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = created.CampaignId
            },
            context);
        alreadyHydrated.Hydrated.Should().BeFalse();

        var archived = await service.ArchiveJourneyStepCampaign(
            new JourneyStepCampaignActionRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = created.CampaignId
            },
            context);
        archived.Status.Should().Be(nameof(CampaignStatus.Completed));
    }
}
