namespace InboxHero.EmailSendingService.Infrastructure;

public interface IEngagementSimulator
{
    Task SimulateEngagementAsync(SendEmail msg, CancellationToken ct = default);
}
