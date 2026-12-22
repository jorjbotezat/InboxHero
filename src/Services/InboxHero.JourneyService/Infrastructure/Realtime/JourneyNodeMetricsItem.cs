namespace InboxHero.JourneyService.Infrastructure.Realtime;

public sealed record JourneyNodeMetricsItem(
    string NodeId,
    long Entered,
    long Waiting,
    long Completed,
    long ConditionTrue,
    long ConditionFalse,
    long Failed);
