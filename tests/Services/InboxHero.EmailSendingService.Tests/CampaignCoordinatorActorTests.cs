namespace InboxHero.EmailSendingService.Tests;

public sealed class CampaignCoordinatorActorTests : IAsyncLifetime
{
    private readonly ActorSystem _actorSystem;
    private readonly TemplateFieldReplacer _replacer;
    private readonly EmailSendingMetrics _metrics;
    private readonly Meter _meter;
    private readonly IOptions<SmtpSettings> _smtpOptions;

    public CampaignCoordinatorActorTests()
    {
        _actorSystem = ActorSystem.Create("campaign-coordinator-tests");

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TrackingBaseUrl"] = "https://track.inboxhero.test",
                ["Analytics:TrackingSignatureSecret"] = "test-secret-at-least-32-chars-long-123456"
            })
            .Build();

        var hostEnv = Substitute.For<IHostEnvironment>();
        hostEnv.EnvironmentName.Returns("Development");
        var signer = new TrackingUrlSigner(config, hostEnv);
        _replacer = new TemplateFieldReplacer(config, signer);

        var meterFactory = Substitute.For<IMeterFactory>();
        _meter = new Meter(EmailSendingMetrics.MeterName);
        meterFactory.Create(Arg.Any<MeterOptions>()).Returns(_meter);
        _metrics = new EmailSendingMetrics(meterFactory);

        _smtpOptions = Options.Create(new SmtpSettings
        {
            Host = "localhost",
            Port = 1025,
            UseSsl = false,
            ConnectTimeoutMs = 5000
        });
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        _meter.Dispose();
        _metrics.Dispose();
        await _actorSystem.Terminate();
    }

    [Theory]
    [InlineData(true, 1000, 250)]
    [InlineData(false, 250, 50)]
    public async Task CampaignCoordinator_UsesCorrectBatchSizeAndPoolSize_DependingOnSimulationMode(
        bool simulateDelivery,
        int expectedBatchSize,
        int expectedPoolSize)
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var firstClaimObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowEmptyClaim = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var repository = Substitute.For<IRedisContactRepository>();
        repository.GetHtmlTemplateAsync("template-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>("<p>Hello {{ contact.first_name }}</p>"));
        repository.GetExtractedLinksAsync("links-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExtractedLink>?>([]));
        repository.GetCampaignMetadataAsync("metadata-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<CachedCampaignMetadata?>(new CachedCampaignMetadata
            {
                FromName = "Test",
                FromEmail = "test@example.com",
                Subject = "Test Subject",
                Name = "Test Campaign"
            }));

        var contact = new ContactSearchDocument
        {
            TenantId = tenantId,
            Id = Guid.NewGuid(),
            Email = "recipient@example.com",
            FirstName = "Recipient",
            CreatedAt = DateTime.UtcNow
        };

        // First call returns 1 contact; second call waits until we inspect the router pool size, then returns empty list
        var claimCallCount = 0;
        repository.ClaimNextBatchAsync("contacts-key", "pending-key", expectedBatchSize, Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                if (Interlocked.Increment(ref claimCallCount) == 1)
                {
                    firstClaimObserved.TrySetResult();
                    return (IReadOnlyList<ContactSearchDocument>)[contact];
                }

                await allowEmptyClaim.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return [];
            });

        var settings = new EmailSendingSettings
        {
            SenderPoolSize = 50,
            BatchSize = 250,
            Simulation = new EmailSimulationSettings
            {
                SenderPoolSize = 250,
                BatchSize = 1000,
                FailureRate = 0.0,
                LatencyMs = 0
            }
        };

        var optionsMonitor = Substitute.For<IOptionsMonitor<EmailSendingSettings>>();
        optionsMonitor.CurrentValue.Returns(settings);

        var featureManager = Substitute.For<IFeatureManager>();
        featureManager.IsEnabledAsync(FeatureFlags.SimulateEmailDelivery).Returns(simulateDelivery);
        featureManager.IsEnabledAsync(FeatureFlags.SimulateEngagement).Returns(false);

        var publisher = Substitute.For<IEmailEventPublisher>();
        var completionTcs = new TaskCompletionSource<CampaignEmailsCompletedEvent>();
        publisher.PublishCampaignCompletedAsync(Arg.Any<CampaignEmailsCompletedEvent>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                completionTcs.TrySetResult(callInfo.Arg<CampaignEmailsCompletedEvent>());
                return Task.CompletedTask;
            });

        var deleteCacheTcs = new TaskCompletionSource();
        repository.DeleteCampaignCacheAsync(
            "contacts-key", "pending-key", "template-key", "metadata-key", "links-key", "segmented-key", Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                deleteCacheTcs.TrySetResult();
                return Task.CompletedTask;
            });

        var breaker = new CircuitBreaker(_actorSystem.Scheduler, 10, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(60));
        var defaultSmtpClientFactory = new SimulatedEmailSmtpClientFactory(new EmailSimulationSettings { FailureRate = 0.0 });
        var serviceProvider = Substitute.For<IServiceProvider>();

        var coordinatorProps = Props.Create(() => new CampaignCoordinatorActor(
            repository,
            _replacer,
            publisher,
            optionsMonitor,
            featureManager,
            _metrics,
            _smtpOptions,
            breaker,
            defaultSmtpClientFactory,
            serviceProvider));

        var coordinator = _actorSystem.ActorOf(coordinatorProps);

        // Act
        coordinator.Tell(new StartCampaignProcessing(
            campaignId,
            tenantId,
            "contacts-key",
            "pending-key",
            "template-key",
            "metadata-key",
            "links-key",
            "segmented-key"));

        // Wait until pool is created and first batch is claimed, then verify actual RoundRobinPool routee count
        await firstClaimObserved.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var poolSelection = _actorSystem.ActorSelection(coordinator.Path / "email-sender-pool");
        var routees = await poolSelection.Ask<Routees>(GetRoutees.Instance, TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);
        routees.Members.Should().HaveCount(expectedPoolSize);

        allowEmptyClaim.TrySetResult();

        // Wait for campaign completion
        var completedEvent = await completionTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await deleteCacheTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // Assert
        completedEvent.Should().NotBeNull();
        completedEvent.CampaignId.Should().Be(campaignId);
        completedEvent.EmailsSent.Should().Be(1);
        completedEvent.EmailsFailed.Should().Be(0);

        // Verify ClaimNextBatchAsync was invoked with expectedBatchSize
        await repository.Received().ClaimNextBatchAsync(
            "contacts-key",
            "pending-key",
            expectedBatchSize,
            Arg.Any<CancellationToken>());

        // Verify RequeueInFlightContactsAsync was invoked on startup
        await repository.Received(1).RequeueInFlightContactsAsync(
            "pending-key",
            Arg.Any<CancellationToken>());

        // Verify AcknowledgeContactsAsync was invoked for the processed contact
        await repository.Received().AcknowledgeContactsAsync(
            "pending-key",
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(contact.Id)),
            Arg.Any<CancellationToken>());

        // Verify DeleteCampaignCacheAsync was invoked
        await repository.Received(1).DeleteCampaignCacheAsync(
            "contacts-key",
            "pending-key",
            "template-key",
            "metadata-key",
            "links-key",
            "segmented-key",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CampaignCoordinator_RequeuesInFlightContactsOnStart_AndBatchesAcknowledgments()
    {
        // Arrange
        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var repository = Substitute.For<IRedisContactRepository>();
        repository.RequeueInFlightContactsAsync("pending-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(5L));

        repository.GetHtmlTemplateAsync("template-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>("<p>Hello {{ contact.first_name }}</p>"));
        repository.GetExtractedLinksAsync("links-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExtractedLink>?>([]));
        repository.GetCampaignMetadataAsync("metadata-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<CachedCampaignMetadata?>(new CachedCampaignMetadata
            {
                FromName = "Test",
                FromEmail = "test@example.com",
                Subject = "Test Subject",
                Name = "Test Campaign"
            }));

        var contact1 = new ContactSearchDocument { TenantId = tenantId, Id = Guid.NewGuid(), Email = "c1@test.com", FirstName = "C1", CreatedAt = DateTime.UtcNow };
        var contact2 = new ContactSearchDocument { TenantId = tenantId, Id = Guid.NewGuid(), Email = "c2@test.com", FirstName = "C2", CreatedAt = DateTime.UtcNow };
        var contact3 = new ContactSearchDocument { TenantId = tenantId, Id = Guid.NewGuid(), Email = "c3@test.com", FirstName = "C3", CreatedAt = DateTime.UtcNow };

        var claimCallCount = 0;
        repository.ClaimNextBatchAsync("contacts-key", "pending-key", 2, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                var call = Interlocked.Increment(ref claimCallCount);
                return call switch
                {
                    1 => Task.FromResult<IReadOnlyList<ContactSearchDocument>>([contact1, contact2]),
                    2 => Task.FromResult<IReadOnlyList<ContactSearchDocument>>([contact3]),
                    _ => Task.FromResult<IReadOnlyList<ContactSearchDocument>>([])
                };
            });

        var acknowledgedBatches = new List<IReadOnlyCollection<Guid>>();
        repository.AcknowledgeContactsAsync("pending-key", Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                lock (acknowledgedBatches)
                {
                    acknowledgedBatches.Add(callInfo.Arg<IReadOnlyCollection<Guid>>().ToArray());
                }
                return Task.CompletedTask;
            });

        var settings = new EmailSendingSettings
        {
            SenderPoolSize = 5,
            BatchSize = 2,
            Simulation = new EmailSimulationSettings
            {
                SenderPoolSize = 5,
                BatchSize = 2,
                FailureRate = 0.0,
                LatencyMs = 0
            }
        };

        var optionsMonitor = Substitute.For<IOptionsMonitor<EmailSendingSettings>>();
        optionsMonitor.CurrentValue.Returns(settings);

        var featureManager = Substitute.For<IFeatureManager>();
        featureManager.IsEnabledAsync(FeatureFlags.SimulateEmailDelivery).Returns(true);
        featureManager.IsEnabledAsync(FeatureFlags.SimulateEngagement).Returns(false);

        var publisher = Substitute.For<IEmailEventPublisher>();
        var completionTcs = new TaskCompletionSource<CampaignEmailsCompletedEvent>();
        publisher.PublishCampaignCompletedAsync(Arg.Any<CampaignEmailsCompletedEvent>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                completionTcs.TrySetResult(callInfo.Arg<CampaignEmailsCompletedEvent>());
                return Task.CompletedTask;
            });

        var deleteCacheTcs = new TaskCompletionSource();
        repository.DeleteCampaignCacheAsync(
            "contacts-key", "pending-key", "template-key", "metadata-key", "links-key", "segmented-key", Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                deleteCacheTcs.TrySetResult();
                return Task.CompletedTask;
            });

        var breaker = new CircuitBreaker(_actorSystem.Scheduler, 10, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(60));
        var defaultSmtpClientFactory = new SimulatedEmailSmtpClientFactory(new EmailSimulationSettings { FailureRate = 0.0 });
        var serviceProvider = Substitute.For<IServiceProvider>();

        var coordinatorProps = Props.Create(() => new CampaignCoordinatorActor(
            repository,
            _replacer,
            publisher,
            optionsMonitor,
            featureManager,
            _metrics,
            _smtpOptions,
            breaker,
            defaultSmtpClientFactory,
            serviceProvider));

        var coordinator = _actorSystem.ActorOf(coordinatorProps);

        // Act
        coordinator.Tell(new StartCampaignProcessing(
            campaignId,
            tenantId,
            "contacts-key",
            "pending-key",
            "template-key",
            "metadata-key",
            "links-key",
            "segmented-key"));

        // Wait for campaign completion
        var completedEvent = await completionTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await deleteCacheTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // Assert
        completedEvent.Should().NotBeNull();
        completedEvent.EmailsSent.Should().Be(3);

        await repository.Received(1).RequeueInFlightContactsAsync(
            "pending-key",
            Arg.Any<CancellationToken>());

        lock (acknowledgedBatches)
        {
            var allAckedIds = acknowledgedBatches.SelectMany(b => b).ToList();
            allAckedIds.Should().HaveCount(3);
            allAckedIds.Should().Contain([contact1.Id, contact2.Id, contact3.Id]);
        }

        await repository.Received(1).DeleteCampaignCacheAsync(
            "contacts-key",
            "pending-key",
            "template-key",
            "metadata-key",
            "links-key",
            "segmented-key",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CampaignCoordinator_WhenTemplateMissingInRedis_PublishesCampaignFailedAndCleansUpCache()
    {
        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var repository = Substitute.For<IRedisContactRepository>();
        repository.GetHtmlTemplateAsync("template-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>(null));
        repository.GetExtractedLinksAsync("links-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExtractedLink>?>([]));
        repository.GetCampaignMetadataAsync("metadata-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<CachedCampaignMetadata?>(null));

        var deleteCacheTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        repository.DeleteCampaignCacheAsync(
            "contacts-key", "pending-key", "template-key", "metadata-key", "links-key", "segmented-key", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                deleteCacheTcs.TrySetResult();
                return Task.CompletedTask;
            });

        var failedTcs = new TaskCompletionSource<CampaignFailedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var publisher = CreateCapturingFailurePublisher(failedTcs);

        var coordinator = CreateCoordinator(repository, publisher);
        var terminated = WatchTermination(coordinator);

        coordinator.Tell(CreateStartMessage(campaignId, tenantId));

        var failedEvent = await failedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await deleteCacheTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await terminated.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        failedEvent.CampaignId.Should().Be(campaignId);
        failedEvent.TenantId.Should().Be(tenantId);
        failedEvent.Reason.Should().Contain("missing");

        await repository.Received(1).DeleteCampaignCacheAsync(
            "contacts-key",
            "pending-key",
            "template-key",
            "metadata-key",
            "links-key",
            "segmented-key",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CampaignCoordinator_WhenLoadCampaignDataFailsAndCleanupThrows_PublishesFailedSwallowsCleanupFailureAndStops()
    {
        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var repository = Substitute.For<IRedisContactRepository>();
        repository.GetHtmlTemplateAsync("template-key", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<string?>(new InvalidOperationException("Redis unavailable")));

        var cleanupStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        repository.DeleteCampaignCacheAsync(
            "contacts-key", "pending-key", "template-key", "metadata-key", "links-key", "segmented-key", Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                cleanupStarted.TrySetResult();
                await releaseCleanup.Task.WaitAsync(TimeSpan.FromSeconds(5));
                throw new InvalidOperationException("Cleanup failed");
            });

        var failedTcs = new TaskCompletionSource<CampaignFailedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var publisher = CreateCapturingFailurePublisher(failedTcs);

        var coordinator = CreateCoordinator(repository, publisher);
        var terminated = WatchTermination(coordinator);

        coordinator.Tell(CreateStartMessage(campaignId, tenantId));

        var failedEvent = await failedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await cleanupStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // Exercise the _stopping guard on duplicate failure and ProcessNextBatch while cleanup is in flight.
        coordinator.Tell(new Akka.Actor.Status.Failure(new InvalidOperationException("duplicate")));
        coordinator.Tell(new ProcessNextBatch(campaignId));

        releaseCleanup.TrySetResult();
        await terminated.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        failedEvent.CampaignId.Should().Be(campaignId);
        failedEvent.TenantId.Should().Be(tenantId);
        failedEvent.Reason.Should().Contain("Redis unavailable");

        await publisher.Received(1).PublishCampaignFailedAsync(
            Arg.Any<CampaignFailedEvent>(), Arg.Any<CancellationToken>());
        await repository.Received(1).DeleteCampaignCacheAsync(
            "contacts-key",
            "pending-key",
            "template-key",
            "metadata-key",
            "links-key",
            "segmented-key",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CampaignCoordinator_WhenPublishFailedThrows_StillCleansUpCacheAndStops()
    {
        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var repository = Substitute.For<IRedisContactRepository>();
        repository.GetHtmlTemplateAsync("template-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>(null));
        repository.GetExtractedLinksAsync("links-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExtractedLink>?>([]));
        repository.GetCampaignMetadataAsync("metadata-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<CachedCampaignMetadata?>(null));

        var publisher = Substitute.For<IEmailEventPublisher>();
        publisher.PublishCampaignFailedAsync(Arg.Any<CampaignFailedEvent>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException(new InvalidOperationException("Kafka unavailable")));

        var coordinator = CreateCoordinator(repository, publisher);
        var terminated = WatchTermination(coordinator);

        coordinator.Tell(CreateStartMessage(campaignId, tenantId));

        await terminated.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        await repository.Received(1).DeleteCampaignCacheAsync(
            "contacts-key",
            "pending-key",
            "template-key",
            "metadata-key",
            "links-key",
            "segmented-key",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CampaignCoordinator_WhenStatusFailureBeforeStart_StopsWithoutCallingDeleteCache()
    {
        var repository = Substitute.For<IRedisContactRepository>();
        var coordinator = CreateCoordinator(repository);
        var terminated = WatchTermination(coordinator);

        coordinator.Tell(new Akka.Actor.Status.Failure(new InvalidOperationException("early failure")));

        await terminated.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        await repository.DidNotReceiveWithAnyArgs().DeleteCampaignCacheAsync(
            default!, default!, default!, default!, default!, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CampaignCoordinator_WhenMaxRetriesExceeded_PublishesCampaignFailedOnceCleansUpCacheAndStops()
    {
        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var claimObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var holdClaim = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var repository = Substitute.For<IRedisContactRepository>();
        repository.GetHtmlTemplateAsync("template-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>("<p>Hello</p>"));
        repository.GetExtractedLinksAsync("links-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExtractedLink>?>([]));
        repository.GetCampaignMetadataAsync("metadata-key", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<CachedCampaignMetadata?>(new CachedCampaignMetadata
            {
                FromName = "Test",
                FromEmail = "test@example.com",
                Subject = "Subject",
                Name = "Campaign"
            }));
        repository.ClaimNextBatchAsync("contacts-key", "pending-key", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                claimObserved.TrySetResult();
                await holdClaim.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return (IReadOnlyList<ContactSearchDocument>)[];
            });

        var failedTcs = new TaskCompletionSource<CampaignFailedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var publisher = CreateCapturingFailurePublisher(failedTcs);

        var coordinator = CreateCoordinator(repository, publisher);
        var terminated = WatchTermination(coordinator);

        coordinator.Tell(CreateStartMessage(campaignId, tenantId));

        await claimObserved.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // MaxFailureRetries is 3; the 4th failure triggers FailAndStop.
        for (var i = 0; i < 4; i++)
        {
            coordinator.Tell(new Akka.Actor.Status.Failure(new InvalidOperationException("Batch claim failed")));
        }

        var failedEvent = await failedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await terminated.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        holdClaim.TrySetResult();

        failedEvent.CampaignId.Should().Be(campaignId);
        failedEvent.TenantId.Should().Be(tenantId);
        failedEvent.Reason.Should().Contain("Batch claim failed");

        await publisher.Received(1).PublishCampaignFailedAsync(
            Arg.Any<CampaignFailedEvent>(), Arg.Any<CancellationToken>());
        await repository.Received(1).DeleteCampaignCacheAsync(
            "contacts-key",
            "pending-key",
            "template-key",
            "metadata-key",
            "links-key",
            "segmented-key",
            Arg.Any<CancellationToken>());
    }

    private IActorRef CreateCoordinator(IRedisContactRepository repository, IEmailEventPublisher? publisher = null)
    {
        var optionsMonitor = Substitute.For<IOptionsMonitor<EmailSendingSettings>>();
        optionsMonitor.CurrentValue.Returns(new EmailSendingSettings
        {
            SenderPoolSize = 2,
            BatchSize = 2,
            Simulation = new EmailSimulationSettings { SenderPoolSize = 2, BatchSize = 2, FailureRate = 0.0, LatencyMs = 0 }
        });

        var featureManager = Substitute.For<IFeatureManager>();
        featureManager.IsEnabledAsync(FeatureFlags.SimulateEmailDelivery).Returns(true);
        featureManager.IsEnabledAsync(FeatureFlags.SimulateEngagement).Returns(false);

        var breaker = new CircuitBreaker(_actorSystem.Scheduler, 10, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(60));
        var defaultSmtpClientFactory = new SimulatedEmailSmtpClientFactory(new EmailSimulationSettings { FailureRate = 0.0 });
        var serviceProvider = Substitute.For<IServiceProvider>();

        var props = Props.Create(() => new CampaignCoordinatorActor(
            repository,
            _replacer,
            publisher ?? Substitute.For<IEmailEventPublisher>(),
            optionsMonitor,
            featureManager,
            _metrics,
            _smtpOptions,
            breaker,
            defaultSmtpClientFactory,
            serviceProvider));

        return _actorSystem.ActorOf(props);
    }

    private Task WatchTermination(IActorRef target)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _actorSystem.ActorOf(Props.Create(() => new TerminationWatcherActor(target, tcs)));
        return tcs.Task;
    }

    private static IEmailEventPublisher CreateCapturingFailurePublisher(TaskCompletionSource<CampaignFailedEvent> tcs)
    {
        var publisher = Substitute.For<IEmailEventPublisher>();
        publisher.PublishCampaignFailedAsync(Arg.Any<CampaignFailedEvent>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                tcs.TrySetResult(callInfo.Arg<CampaignFailedEvent>());
                return Task.CompletedTask;
            });
        return publisher;
    }

    private static StartCampaignProcessing CreateStartMessage(Guid campaignId, Guid tenantId) =>
        new(campaignId, tenantId, "contacts-key", "pending-key", "template-key", "metadata-key", "links-key", "segmented-key");

    private sealed class TerminationWatcherActor : ReceiveActor
    {
        public TerminationWatcherActor(IActorRef target, TaskCompletionSource tcs)
        {
            Context.Watch(target);
            Receive<Terminated>(_ =>
            {
                tcs.TrySetResult();
                Context.Stop(Self);
            });
        }
    }
}
