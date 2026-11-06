using InboxHero.Shared.Contracts.Analytics;

namespace InboxHero.EmailSendingService.Infrastructure;

public interface IEngagementSimulator
{
    Task SimulateEngagementAsync(SendEmail msg, CancellationToken ct = default);
}

public sealed class SimulatedEngagementGenerator(
    IEmailEventPublisher eventPublisher,
    EmailSimulationSettings simulationSettings) : IEngagementSimulator
{
    public async Task SimulateEngagementAsync(SendEmail msg, CancellationToken ct = default)
    {
        var openRate = Math.Clamp(simulationSettings.OpenRate, 0.0, 1.0);
        if (Random.Shared.NextDouble() >= openRate)
        {
            return;
        }

        // Generate 1 to 3 opens
        var openCount = Random.Shared.Next(1, 4);
        var baseOpenTimestamp = DateTimeOffset.UtcNow.AddSeconds(Random.Shared.Next(5, 3600));

        for (var i = 0; i < openCount; i++)
        {
            ct.ThrowIfCancellationRequested();
            var openTimestamp = i == 0 ? baseOpenTimestamp : baseOpenTimestamp.AddSeconds(Random.Shared.Next(10, 1800));
            var openEvent = new AnalyticsEventIngested(
                Id: $"{msg.CampaignId}-{msg.Contact.Id}-EmailOpened-sim-{i}-{Guid.CreateVersion7():N}",
                EventType: AnalyticsEventType.EmailOpened,
                CampaignId: msg.CampaignId,
                ContactId: msg.Contact.Id,
                TenantId: msg.TenantId,
                Timestamp: openTimestamp,
                LinkId: null,
                Url: null,
                UserAgent: "Simulated/InboxHeroLoadTest",
                IpHash: null);

            await eventPublisher.PublishAnalyticsEventAsync(openEvent, ct);
        }

        var clickRate = Math.Clamp(simulationSettings.ClickRate, 0.0, 1.0);
        if (msg.Links.Count > 0 && Random.Shared.NextDouble() < clickRate)
        {
            var distinctCount = Math.Min(2, msg.Links.Count);
            var selectedLinks = msg.Links
                .OrderBy(_ => Random.Shared.Next())
                .Take(distinctCount)
                .ToList();

            foreach (var link in selectedLinks)
            {
                ct.ThrowIfCancellationRequested();
                var clickTimestamp = baseOpenTimestamp.AddSeconds(Random.Shared.Next(1, 300));
                var clickEvent = new AnalyticsEventIngested(
                    Id: $"{msg.CampaignId}-{msg.Contact.Id}-LinkClicked-sim-{link.LinkId}-{Guid.CreateVersion7():N}",
                    EventType: AnalyticsEventType.LinkClicked,
                    CampaignId: msg.CampaignId,
                    ContactId: msg.Contact.Id,
                    TenantId: msg.TenantId,
                    Timestamp: clickTimestamp,
                    LinkId: link.LinkId,
                    Url: link.OriginalUrl,
                    UserAgent: "Simulated/InboxHeroLoadTest",
                    IpHash: null);

                await eventPublisher.PublishAnalyticsEventAsync(clickEvent, ct);
            }
        }
    }
}
