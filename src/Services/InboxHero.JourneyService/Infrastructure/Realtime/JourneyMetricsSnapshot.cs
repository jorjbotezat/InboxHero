namespace InboxHero.JourneyService.Infrastructure.Realtime;

public sealed record JourneyMetricsSnapshot(
    Guid JourneyId,
    int TotalEnrolled,
    int ActiveCount,
    int WaitingCount,
    int CompletedCount,
    int ExitedCount,
    int FailedCount,
    IReadOnlyList<JourneyNodeMetricsItem> Nodes,
    DateTime GeneratedAtUtc);
