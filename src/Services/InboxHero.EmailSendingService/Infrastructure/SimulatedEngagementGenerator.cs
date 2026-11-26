using Google.Protobuf.WellKnownTypes;
using InboxHero.AnalyticsService.Grpc;

namespace InboxHero.EmailSendingService.Infrastructure;

public interface IEngagementSimulator
{
    Task SimulateEngagementAsync(SendEmail msg, CancellationToken ct = default);
}

public sealed class SimulatedEngagementGenerator(
    TrackingSimulation.TrackingSimulationClient trackingClient,
    TrackingUrlSigner signer,
    EmailSimulationSettings simulationSettings) : IEngagementSimulator
{
    public async Task SimulateEngagementAsync(SendEmail msg, CancellationToken ct = default)
    {
        var openRate = Math.Clamp(simulationSettings.OpenRate, 0.0, 1.0);
        if (Random.Shared.NextDouble() >= openRate)
        {
            return;
        }

        // Generate 1 to 3 opens and optional clicks concurrently
        var openCount = Random.Shared.Next(1, 4);
        var baseOpenTimestamp = DateTimeOffset.UtcNow.AddSeconds(Random.Shared.Next(5, 3600));
        var openSig = signer.ComputeOpenSignature(msg.CampaignId, msg.Contact.Id);
        List<Task> tasks = [with(capacity: openCount + 2)];

        for (var i = 0; i < openCount; i++)
        {
            ct.ThrowIfCancellationRequested();
            var openTimestamp = i == 0 ? baseOpenTimestamp : baseOpenTimestamp.AddSeconds(Random.Shared.Next(10, 1800));

            var request = new TrackOpenRequest
            {
                CampaignId = msg.CampaignId.ToString(),
                ContactId = msg.Contact.Id.ToString(),
                Signature = openSig,
                Timestamp = Timestamp.FromDateTimeOffset(openTimestamp),
                UserAgent = "Simulated/InboxHeroLoadTest"
            };

            tasks.Add(TrackOpenWithRetryAsync(request, ct));
        }

        var clickRate = Math.Clamp(simulationSettings.ClickRate, 0.0, 1.0);
        if (msg.Links.Count > 0 && Random.Shared.NextDouble() < clickRate)
        {
            var distinctCount = Math.Min(2, msg.Links.Count);
            var selectedLinks = msg.Links
                .OrderBy(_ => Random.Shared.Next())
                .Take(distinctCount)
                .ToList();

            foreach (var linkId in selectedLinks.Select(link => link.LinkId))
            {
                ct.ThrowIfCancellationRequested();
                var clickTimestamp = baseOpenTimestamp.AddSeconds(Random.Shared.Next(1, 300));
                var clickSig = signer.ComputeClickSignature(linkId, msg.CampaignId, msg.Contact.Id);

                var request = new TrackClickRequest
                {
                    CampaignId = msg.CampaignId.ToString(),
                    ContactId = msg.Contact.Id.ToString(),
                    LinkId = linkId.ToString(),
                    Signature = clickSig,
                    Timestamp = Timestamp.FromDateTimeOffset(clickTimestamp),
                    UserAgent = "Simulated/InboxHeroLoadTest"
                };

                tasks.Add(TrackClickWithRetryAsync(request, ct));
            }
        }

        await Task.WhenAll(tasks);
    }

    private async Task TrackOpenWithRetryAsync(TrackOpenRequest request, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var response = await trackingClient.TrackOpenAsync(request, cancellationToken: ct);
            if (response.Success || response.Message != "Campaign not found")
            {
                return;
            }
            await Task.Delay(200, ct);
        }
    }

    private async Task TrackClickWithRetryAsync(TrackClickRequest request, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var response = await trackingClient.TrackClickAsync(request, cancellationToken: ct);
            if (response.Success || response.Message != "Link not found or campaign mismatch")
            {
                return;
            }
            await Task.Delay(200, ct);
        }
    }
}
