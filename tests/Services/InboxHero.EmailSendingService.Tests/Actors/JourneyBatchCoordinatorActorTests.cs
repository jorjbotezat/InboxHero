namespace InboxHero.EmailSendingService.Tests.Actors;

public sealed class JourneyBatchCoordinatorActorTests
{
    [Fact]
    public async Task ProcessBatch_HydratesMissingCache_PropagatesEnrollmentId_AndPreservesTemplateCache()
    {
        var tenantId = Guid.NewGuid();
        var journeyId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var batchId = Guid.NewGuid();
        var enrollmentId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        var redisRepo = Substitute.For<IRedisContactRepository>();
        var hydrated = false;
        redisRepo.GetHtmlTemplateAsync("tpl-key", Arg.Any<CancellationToken>())
            .Returns(_ => hydrated ? "<html><body>Hello {{firstName}}</body></html>" : null);
        redisRepo.GetCampaignMetadataAsync("meta-key", Arg.Any<CancellationToken>())
            .Returns(_ => hydrated
                ? new CachedCampaignMetadata { FromName = "Acme", FromEmail = "hi@acme.com", Subject = "Hi", Name = "Step 1" }
                : null);
        redisRepo.GetExtractedLinksAsync("links-key", Arg.Any<CancellationToken>())
            .Returns(_ => hydrated ? [] : null);

        var claimedOnce = false;
        redisRepo.ClaimNextJourneyBatchAsync("contacts-key", "pending-key", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                if (claimedOnce)
                {
                    return Task.FromResult<IReadOnlyList<JourneyBatchContactItem>>([]);
                }

                claimedOnce = true;
                return Task.FromResult<IReadOnlyList<JourneyBatchContactItem>>([
                    new JourneyBatchContactItem(
                        new ContactSearchDocument { Id = contactId, TenantId = tenantId, Email = "alice@acme.com", FirstName = "Alice" },
                        enrollmentId)
                ]);
            });

        var cacheHydrator = Substitute.For<IJourneyStepCacheHydrator>();
        cacheHydrator.EnsureHydratedAsync(tenantId, campaignId, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                hydrated = true;
                return Task.CompletedTask;
            });

        var completedTcs = new TaskCompletionSource<JourneyBatchEmailsCompletedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sentEvents = new List<EmailSentEvent>();
        var eventPublisher = Substitute.For<IEmailEventPublisher>();
        eventPublisher.PublishEmailSentAsync(Arg.Any<EmailSentEvent>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                sentEvents.Add(ci.Arg<EmailSentEvent>());
                return Task.CompletedTask;
            });
        eventPublisher.PublishJourneyBatchCompletedAsync(Arg.Any<JourneyBatchEmailsCompletedEvent>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                completedTcs.TrySetResult(ci.Arg<JourneyBatchEmailsCompletedEvent>());
                return Task.CompletedTask;
            });

        var smtpClient = Substitute.For<IEmailSmtpClient>();
        smtpClient.IsConnected.Returns(true);
        smtpClient.DeliveryMode.Returns("simulated");
        var smtpFactory = Substitute.For<IEmailSmtpClientFactory>();
        smtpFactory.Create(Arg.Any<int>()).Returns(smtpClient);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TrackingBaseUrl"] = "https://track.example.com",
                ["TrackingSigningSecret"] = "super-secret-signing-key-for-unit-tests-123456"
            })
            .Build();

        var hostEnv = Substitute.For<IHostEnvironment>();
        hostEnv.EnvironmentName.Returns(Environments.Development);
        var meterFactory = Substitute.For<IMeterFactory>();
        meterFactory.Create(Arg.Any<MeterOptions>()).Returns(ci => new Meter(ci.Arg<MeterOptions>()));

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton(new TrackingUrlSigner(config, hostEnv));
        services.AddSingleton<TemplateFieldReplacer>();
        services.AddSingleton(redisRepo);
        services.AddSingleton(eventPublisher);
        services.AddSingleton(cacheHydrator);
        services.AddSingleton(smtpFactory);
        services.AddSingleton(new EmailSendingMetrics(meterFactory));
        services.AddSingleton(Options.Create(new SmtpSettings { Host = "localhost", Port = 1025 }));
        services.AddSingleton(Options.Create(new EmailSendingSettings { BatchSize = 50, SenderPoolSize = 2 }));

        ActorSystem? system = null;
        services.AddSingleton(_ => new CircuitBreaker(system!.Scheduler, 5, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)));
        var sp = services.BuildServiceProvider();

        var setup = BootstrapSetup.Create().And(DependencyResolverSetup.Create(sp));
        system = ActorSystem.Create("JourneyBatchTest", setup);

        try
        {
            var coordinator = system.ActorOf(
                DependencyResolver.For(system).Props<JourneyBatchCoordinatorActor>(),
                "journey-batch-coordinator");

            coordinator.Tell(new ProcessJourneyEmailBatch(
                batchId, journeyId, campaignId, tenantId,
                "meta-key", "contacts-key", "pending-key", "tpl-key", "links-key", 1));

            var completed = await completedTcs.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

            completed.BatchId.Should().Be(batchId);
            completed.CampaignId.Should().Be(campaignId);
            completed.EmailsSent.Should().Be(1);
            completed.EmailsFailed.Should().Be(0);

            sentEvents.Should().ContainSingle(e =>
                e.CampaignId == campaignId &&
                e.ContactId == contactId &&
                e.JourneyEnrollmentId == enrollmentId);

            await cacheHydrator.Received(1).EnsureHydratedAsync(tenantId, campaignId, Arg.Any<CancellationToken>());
            await redisRepo.Received(1).DeleteJourneyBatchCacheAsync("contacts-key", "pending-key", Arg.Any<CancellationToken>());
            await redisRepo.DidNotReceive().DeleteCampaignCacheAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(),
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        }
        finally
        {
            await system.Terminate();
        }
    }

    [Fact]
    public async Task JourneyEmailBatchQueuedEventHandler_ForwardsToCoordinatorActor()
    {
        var system = ActorSystem.Create("JourneyHandlerTest");
        try
        {
            var received = new TaskCompletionSource<ProcessJourneyEmailBatch>(TaskCreationOptions.RunContinuationsAsynchronously);
            var probeActor = system.ActorOf(Props.Create(() => new CaptureActor(received)));
            var requiredActor = Substitute.For<IRequiredActor<JourneyBatchCoordinatorActor>>();
            requiredActor.GetAsync(Arg.Any<CancellationToken>()).Returns(probeActor);

            var handler = new JourneyEmailBatchQueuedEventHandler(
                requiredActor,
                NullLogger<JourneyEmailBatchQueuedEventHandler>.Instance);

            var evt = new JourneyEmailBatchQueuedEvent(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                "meta", "contacts", "pending", "tpl", "links", 5);

            await handler.Handle(evt, TestContext.Current.CancellationToken);
            var msg = await received.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            msg.BatchId.Should().Be(evt.BatchId);
            msg.RecipientCount.Should().Be(5);
        }
        finally
        {
            await system.Terminate();
        }
    }

    [Fact]
    public async Task RedisContactRepository_ClaimNextJourneyBatchAndDelete_WorksAndPreservesTemplateKeys()
    {
        var contactId = Guid.NewGuid();
        var enrollmentId = Guid.NewGuid();
        var item = new JourneyBatchContactItem(
            new ContactSearchDocument { Id = contactId, TenantId = Guid.NewGuid(), Email = "a@b.com" },
            enrollmentId);
        var json = JsonSerializer.Serialize(item, JsonSerializerOptions.Web);

        var db = Substitute.For<IDatabase>();
        db.ScriptEvaluateAsync(Arg.Any<string>(), Arg.Any<RedisKey[]>(), Arg.Any<RedisValue[]>(), Arg.Any<CommandFlags>())
            .Returns(RedisResult.Create([(RedisValue)contactId.ToString()]));
        db.HashGetAsync("contacts-key", Arg.Any<RedisValue[]>(), Arg.Any<CommandFlags>())
            .Returns([(RedisValue)json]);

        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(db);

        var repo = new RedisContactRepository(redis);
        var claimed = await repo.ClaimNextJourneyBatchAsync("contacts-key", "pending-key", 10, TestContext.Current.CancellationToken);

        claimed.Should().ContainSingle(i => i.JourneyEnrollmentId == enrollmentId && i.Contact.Id == contactId);

        await repo.DeleteJourneyBatchCacheAsync("contacts-key", "pending-key", TestContext.Current.CancellationToken);
        await db.Received(1).KeyDeleteAsync((RedisKey)"pending-key", Arg.Any<CommandFlags>());
        await db.Received(1).KeyDeleteAsync((RedisKey)"contacts-key", Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task GrpcJourneyStepCacheHydratorAndKafkaPublisher_InvokeDownstreamClients()
    {
        var grpcClient = Substitute.For<JourneyCampaignsService.JourneyCampaignsServiceClient>();
        grpcClient.EnsureJourneyStepCacheHydratedAsync(
                Arg.Any<JourneyStepCampaignActionRequest>(),
                Arg.Any<Metadata?>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => new AsyncUnaryCall<JourneyStepCacheHydratedResponse>(
                Task.FromResult(new JourneyStepCacheHydratedResponse { Hydrated = true }),
                Task.FromResult(new Metadata()),
                () => global::Grpc.Core.Status.DefaultSuccess,
                () => [],
                () => { }));

        var hydrator = new GrpcJourneyStepCacheHydrator(grpcClient);
        await hydrator.EnsureHydratedAsync(Guid.NewGuid(), Guid.NewGuid(), TestContext.Current.CancellationToken);

        var producer = Substitute.For<Confluent.Kafka.IProducer<string, string>>();
        producer.ProduceAsync(Arg.Any<string>(), Arg.Any<Confluent.Kafka.Message<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(new Confluent.Kafka.DeliveryResult<string, string>());

        var publisher = new KafkaEmailEventPublisher(producer);
        await publisher.PublishJourneyBatchCompletedAsync(
            new JourneyBatchEmailsCompletedEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, 1, 0, DateTime.UtcNow),
            TestContext.Current.CancellationToken);

        await producer.Received(1).ProduceAsync("email-events", Arg.Any<Confluent.Kafka.Message<string, string>>(), Arg.Any<CancellationToken>());
    }

    private sealed class CaptureActor : ReceiveActor
    {
        public CaptureActor(TaskCompletionSource<ProcessJourneyEmailBatch> tcs) =>
            Receive<ProcessJourneyEmailBatch>(msg => tcs.TrySetResult(msg));
    }
}
