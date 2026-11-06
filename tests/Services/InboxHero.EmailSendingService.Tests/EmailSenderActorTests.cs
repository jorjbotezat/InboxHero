using Akka.Actor;
using Akka.Pattern;
using FluentAssertions;
using InboxHero.EmailSendingService.Actors;
using InboxHero.EmailSendingService.Actors.Messages;
using InboxHero.EmailSendingService.Infrastructure;
using InboxHero.EmailSendingService.Infrastructure.Smtp;
using InboxHero.Shared.Contracts.Analytics;
using InboxHero.Shared.Contracts.Campaigns;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Contracts.Emails;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using System.Diagnostics.Metrics;
using Xunit;

namespace InboxHero.EmailSendingService.Tests;

public sealed class EmailSenderActorTests : IAsyncLifetime
{
    private readonly ActorSystem _actorSystem;
    private readonly TemplateFieldReplacer _replacer;
    private readonly EmailSendingMetrics _metrics;
    private readonly Meter _meter;
    private readonly IOptions<SmtpSettings> _smtpOptions;

    public EmailSenderActorTests()
    {
        _actorSystem = ActorSystem.Create("email-sender-actor-tests");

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

    private CircuitBreaker CreateBreaker(int maxFailures = 10) =>
        new(_actorSystem.Scheduler, maxFailures, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(60));

    private SendEmail CreateSendEmail(string templateHtml = "<p>Hello {{ contact.first_name }}</p>", List<ExtractedLink>? links = null)
    {
        var template = _replacer.ParseTemplate(templateHtml);
        var contact = new ContactSearchDocument
        {
            TenantId = Guid.NewGuid(),
            Id = Guid.NewGuid(),
            Email = "user@example.com",
            FirstName = "Jane",
            LastName = "Doe",
            CreatedAt = DateTime.UtcNow
        };
        return new SendEmail(
            CampaignId: Guid.NewGuid(),
            TenantId: contact.TenantId,
            Contact: contact,
            FromName: "Test Sender",
            FromEmail: "sender@example.com",
            Subject: "Test Subject",
            ParsedTemplate: template,
            Links: links ?? [new ExtractedLink(Guid.NewGuid(), "https://example.com/click", 0)]);
    }

    [Fact]
    public async Task SendEmail_WithFailureRateZero_ConnectsRendersHtmlAndPublishesSent()
    {
        // Arrange
        var publisher = Substitute.For<IEmailEventPublisher>();
        var settings = new EmailSimulationSettings { FailureRate = 0.0, LatencyMs = 0 };
        var factory = new SimulatedEmailSmtpClientFactory(settings);
        var breaker = CreateBreaker();

        var actor = _actorSystem.ActorOf(Props.Create(() =>
            new EmailSenderActor(_smtpOptions, _replacer, publisher, breaker, _metrics, factory, null)));

        var msg = CreateSendEmail();

        // Act
        var result = await actor.Ask<EmailSendResult>(msg, TimeSpan.FromSeconds(5));

        // Assert
        result.Should().NotBeNull();
        result.Success.Should().BeTrue();
        result.CampaignId.Should().Be(msg.CampaignId);
        result.ContactId.Should().Be(msg.Contact.Id);

        await publisher.Received(1).PublishEmailSentAsync(
            Arg.Is<EmailSentEvent>(e => e.CampaignId == msg.CampaignId && e.ContactId == msg.Contact.Id),
            Arg.Any<CancellationToken>());
        await publisher.DidNotReceive().PublishEmailFailedAsync(
            Arg.Any<EmailFailedEvent>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendEmail_WithFailureRateOneAcross15Sends_CatchesSmtpCommandExceptionWithoutTrippingCircuitBreaker()
    {
        // Arrange
        var publisher = Substitute.For<IEmailEventPublisher>();
        var settings = new EmailSimulationSettings { FailureRate = 1.0, LatencyMs = 0 };
        var factory = new SimulatedEmailSmtpClientFactory(settings);
        // maxFailures = 5: if recipient rejections tripped the breaker, send #6+ would fail with OpenCircuitException
        var breaker = CreateBreaker(maxFailures: 5);

        var actor = _actorSystem.ActorOf(Props.Create(() =>
            new EmailSenderActor(_smtpOptions, _replacer, publisher, breaker, _metrics, factory, null)));

        // Act & Assert 15 consecutive sends
        for (var i = 0; i < 15; i++)
        {
            var msg = CreateSendEmail();
            var result = await actor.Ask<EmailSendResult>(msg, TimeSpan.FromSeconds(5));

            result.Should().NotBeNull();
            result.Success.Should().BeFalse();
            result.ErrorMessage.Should().StartWith("Simulated SMTP");
            result.ErrorMessage.Should().NotContain("OpenCircuitException");
        }

        await publisher.Received(15).PublishEmailFailedAsync(
            Arg.Any<EmailFailedEvent>(),
            Arg.Any<CancellationToken>());
        await publisher.DidNotReceive().PublishEmailSentAsync(
            Arg.Any<EmailSentEvent>(),
            Arg.Any<CancellationToken>());
        await publisher.DidNotReceive().PublishAnalyticsEventAsync(
            Arg.Any<AnalyticsEventIngested>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendEmail_WithEngagementSimulator_PublishesSentAndEngagementEvents()
    {
        // Arrange
        var publisher = Substitute.For<IEmailEventPublisher>();
        var settings = new EmailSimulationSettings
        {
            FailureRate = 0.0,
            OpenRate = 1.0,
            ClickRate = 1.0,
            LatencyMs = 0
        };
        var factory = new SimulatedEmailSmtpClientFactory(settings);
        var engagementSimulator = new SimulatedEngagementGenerator(publisher, settings);
        var breaker = CreateBreaker();

        var actor = _actorSystem.ActorOf(Props.Create(() =>
            new EmailSenderActor(_smtpOptions, _replacer, publisher, breaker, _metrics, factory, engagementSimulator)));

        var link = new ExtractedLink(Guid.NewGuid(), "https://example.com/promo", 0);
        var msg = CreateSendEmail(links: [link]);

        // Act
        var result = await actor.Ask<EmailSendResult>(msg, TimeSpan.FromSeconds(5));

        // Assert
        result.Should().NotBeNull();
        result.Success.Should().BeTrue();

        await publisher.Received(1).PublishEmailSentAsync(
            Arg.Is<EmailSentEvent>(e => e.CampaignId == msg.CampaignId && e.ContactId == msg.Contact.Id),
            Arg.Any<CancellationToken>());

        await publisher.Received().PublishAnalyticsEventAsync(
            Arg.Is<AnalyticsEventIngested>(e =>
                e.CampaignId == msg.CampaignId &&
                e.ContactId == msg.Contact.Id &&
                e.EventType == AnalyticsEventType.EmailOpened &&
                e.UserAgent == "Simulated/InboxHeroLoadTest"),
            Arg.Any<CancellationToken>());

        await publisher.Received().PublishAnalyticsEventAsync(
            Arg.Is<AnalyticsEventIngested>(e =>
                e.CampaignId == msg.CampaignId &&
                e.ContactId == msg.Contact.Id &&
                e.EventType == AnalyticsEventType.LinkClicked &&
                e.LinkId == link.LinkId &&
                e.Url == link.OriginalUrl &&
                e.UserAgent == "Simulated/InboxHeroLoadTest"),
            Arg.Any<CancellationToken>());
    }
}
