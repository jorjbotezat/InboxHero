using Akka.Actor;
using Akka.Pattern;
using Akka.Routing;
using FluentAssertions;
using InboxHero.EmailSendingService.Actors;
using InboxHero.EmailSendingService.Actors.Messages;
using InboxHero.EmailSendingService.Infrastructure;
using InboxHero.EmailSendingService.Infrastructure.Smtp;
using InboxHero.Shared.Contracts.Campaigns;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Contracts.Emails;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.FeatureManagement;
using NSubstitute;
using System.Diagnostics.Metrics;
using Xunit;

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

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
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
        repository.GetHtmlTemplateAsync("template-key")
            .Returns(Task.FromResult<string?>("<p>Hello {{ contact.first_name }}</p>"));
        repository.GetExtractedLinksAsync("links-key")
            .Returns(Task.FromResult<IReadOnlyList<ExtractedLink>?>([]) );
        repository.GetCampaignMetadataAsync("metadata-key")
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
            "links-key"));

        // Wait until pool is created and first batch is claimed, then verify actual RoundRobinPool routee count
        await firstClaimObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var poolSelection = _actorSystem.ActorSelection(coordinator.Path / "email-sender-pool");
        var routees = await poolSelection.Ask<Routees>(GetRoutees.Instance, TimeSpan.FromSeconds(5));
        routees.Members.Should().HaveCount(expectedPoolSize);

        allowEmptyClaim.TrySetResult();

        // Wait for campaign completion
        var completedEvent = await completionTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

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
    }
}
