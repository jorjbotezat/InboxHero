namespace InboxHero.EmailSendingService.Infrastructure;

public sealed class EmailSendingSettings
{
    // Pool of 50 gives ~1,000 emails/sec at 50ms SMTP round-trip.
    // Tune higher for faster relays; lower if the SMTP server has connection limits.
    public int SenderPoolSize { get; set; } = 50;

    // 250 contacts per Redis claim reduces round-trips from 2,000 → ~400 for a 100K campaign.
    public int BatchSize { get; set; } = 250;

    public EmailSimulationSettings Simulation { get; set; } = new();
}
