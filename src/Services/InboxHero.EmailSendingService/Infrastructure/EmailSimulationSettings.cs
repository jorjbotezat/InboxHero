namespace InboxHero.EmailSendingService.Infrastructure;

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
