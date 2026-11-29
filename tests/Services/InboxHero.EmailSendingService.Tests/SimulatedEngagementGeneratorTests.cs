using FluentAssertions;
using Grpc.Core;
using InboxHero.AnalyticsService.Grpc;
using InboxHero.EmailSendingService.Actors.Messages;
using InboxHero.EmailSendingService.Infrastructure;
using InboxHero.Shared.Contracts.Campaigns;
using InboxHero.Shared.Contracts.Contacts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using Xunit;

namespace InboxHero.EmailSendingService.Tests;

public sealed class SimulatedEngagementGeneratorTests
{
    private readonly TrackingSimulation.TrackingSimulationClient _trackingClient;
    private readonly TrackingUrlSigner _signer;

    public SimulatedEngagementGeneratorTests()
    {
        _trackingClient = Substitute.For<TrackingSimulation.TrackingSimulationClient>();

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Analytics:TrackingSignatureSecret"] = "simulated-test-signature-secret-key-12345"
            })
            .Build();

        var hostEnv = Substitute.For<IHostEnvironment>();
        hostEnv.EnvironmentName.Returns("Development");
        _signer = new TrackingUrlSigner(config, hostEnv);

        _trackingClient
            .TrackOpenAsync(Arg.Any<TrackOpenRequest>(), cancellationToken: Arg.Any<CancellationToken>())
            .Returns(CreateAsyncUnaryCall(new TrackResponse { Success = true, Message = "Open event tracked" }));

        _trackingClient
            .TrackClickAsync(Arg.Any<TrackClickRequest>(), cancellationToken: Arg.Any<CancellationToken>())
            .Returns(CreateAsyncUnaryCall(new TrackResponse { Success = true, Message = "Click event tracked" }));
    }

    private static AsyncUnaryCall<TrackResponse> CreateAsyncUnaryCall(TrackResponse response)
    {
        return new AsyncUnaryCall<TrackResponse>(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { });
    }

    [Fact]
    public async Task SimulateEngagementAsync_WhenOpenRateIsOne_SendsOpenAndClickViaGrpc()
    {
        // Arrange
        var settings = new EmailSimulationSettings
        {
            OpenRate = 1.0,
            ClickRate = 1.0
        };

        var generator = new SimulatedEngagementGenerator(_trackingClient, _signer, settings);

        var campaignId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var contact = new ContactSearchDocument
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Email = "user@example.com",
            FirstName = "John"
        };
        var link = new ExtractedLink(linkId, "https://example.com/item", 0);

        var template = Substitute.For<Fluid.IFluidTemplate>();

        var msg = new SendEmail(
            CampaignId: campaignId,
            TenantId: contact.TenantId,
            Contact: contact,
            FromName: "Sender",
            FromEmail: "sender@example.com",
            Subject: "Test",
            ParsedTemplate: template,
            Links: [link]);

        // Act
        await generator.SimulateEngagementAsync(msg, TestContext.Current.CancellationToken);

        // Assert
        var expectedOpenSig = _signer.ComputeOpenSignature(campaignId, contact.Id);
        var expectedClickSig = _signer.ComputeClickSignature(linkId, campaignId, contact.Id);

        _ = _trackingClient.Received().TrackOpenAsync(
            Arg.Is<TrackOpenRequest>(r =>
                r.CampaignId == campaignId.ToString() &&
                r.ContactId == contact.Id.ToString() &&
                r.Signature == expectedOpenSig),
            cancellationToken: Arg.Any<CancellationToken>());

        _ = _trackingClient.Received().TrackClickAsync(
            Arg.Is<TrackClickRequest>(r =>
                r.CampaignId == campaignId.ToString() &&
                r.ContactId == contact.Id.ToString() &&
                r.LinkId == linkId.ToString() &&
                r.Signature == expectedClickSig),
            cancellationToken: Arg.Any<CancellationToken>());

        _trackingClient.ReceivedCalls().Should().HaveCountGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task SimulateEngagementAsync_WhenOpenRateIsZero_DoesNotCallTrackingService()
    {
        // Arrange
        var settings = new EmailSimulationSettings
        {
            OpenRate = 0.0,
            ClickRate = 1.0
        };

        var generator = new SimulatedEngagementGenerator(_trackingClient, _signer, settings);

        var template = Substitute.For<Fluid.IFluidTemplate>();

        var msg = new SendEmail(
            CampaignId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            Contact: new ContactSearchDocument { Id = Guid.NewGuid(), TenantId = Guid.NewGuid(), Email = "user@example.com" },
            FromName: "Sender",
            FromEmail: "sender@example.com",
            Subject: "Test",
            ParsedTemplate: template,
            Links: []);

        // Act
        await generator.SimulateEngagementAsync(msg, TestContext.Current.CancellationToken);

        // Assert
        _ = _trackingClient.DidNotReceive().TrackOpenAsync(
            Arg.Any<TrackOpenRequest>(),
            cancellationToken: Arg.Any<CancellationToken>());

        _ = _trackingClient.DidNotReceive().TrackClickAsync(
            Arg.Any<TrackClickRequest>(),
            cancellationToken: Arg.Any<CancellationToken>());

        _trackingClient.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task SimulateEngagementAsync_WhenCampaignNotYetSynced_RetriesUntilSuccess()
    {
        // Arrange
        var callCount = 0;
        _trackingClient
            .TrackOpenAsync(Arg.Any<TrackOpenRequest>(), cancellationToken: Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                callCount++;
                return callCount == 1
                    ? CreateAsyncUnaryCall(new TrackResponse { Success = false, Message = "Campaign not found" })
                    : CreateAsyncUnaryCall(new TrackResponse { Success = true, Message = "Open event tracked" });
            });

        var settings = new EmailSimulationSettings
        {
            OpenRate = 1.0,
            ClickRate = 0.0
        };

        var generator = new SimulatedEngagementGenerator(_trackingClient, _signer, settings);
        var template = Substitute.For<Fluid.IFluidTemplate>();

        var msg = new SendEmail(
            CampaignId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            Contact: new ContactSearchDocument { Id = Guid.NewGuid(), TenantId = Guid.NewGuid(), Email = "user@example.com" },
            FromName: "Sender",
            FromEmail: "sender@example.com",
            Subject: "Test",
            ParsedTemplate: template,
            Links: []);

        // Act
        await generator.SimulateEngagementAsync(msg, TestContext.Current.CancellationToken);

        // Assert — first open retried once after "Campaign not found", so total calls >= 2
        callCount.Should().BeGreaterThanOrEqualTo(2);
    }
}
