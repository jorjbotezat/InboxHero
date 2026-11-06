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

public sealed class EmailSimulationSettings
{
    // Higher actor pool size in simulation mode since no TCP sockets are opened to Mailpit,
    // keeping the pipeline saturated while actors await Kafka LingerMs batch flushes.
    public int SenderPoolSize { get; set; } = 250;

    // Larger Redis claim batch size in simulation mode (100 claims for 100k contacts) so
    // the larger actor pool is never starved by Redis round-trips.
    public int BatchSize { get; set; } = 1000;

    public int LatencyMs { get; set; }
    public double FailureRate { get; set; } = 0.02;
    public double OpenRate { get; set; } = 0.35;
    public double ClickRate { get; set; } = 0.12;
}
