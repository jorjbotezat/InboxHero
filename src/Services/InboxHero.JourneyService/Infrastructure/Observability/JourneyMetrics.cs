namespace InboxHero.JourneyService.Infrastructure.Observability;

public sealed class JourneyMetrics : IDisposable
{
    public const string MeterName = "InboxHero.JourneyService";

    private readonly Meter _meter;
    private readonly Counter<long> _enrollmentsCreated;
    private readonly Counter<long> _stepsExecuted;
    private readonly Counter<long> _emailsQueued;
    private readonly Counter<long> _orphanedLeasesReclaimed;
    private readonly Counter<long> _dispatchReconciliations;

    public JourneyMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create(MeterName);
        _enrollmentsCreated = _meter.CreateCounter<long>("journeys.enrollments.created");
        _stepsExecuted = _meter.CreateCounter<long>("journeys.steps.executed");
        _emailsQueued = _meter.CreateCounter<long>("journeys.emails.queued");
        _orphanedLeasesReclaimed = _meter.CreateCounter<long>("journeys.leases.reclaimed");
        _dispatchReconciliations = _meter.CreateCounter<long>("journeys.dispatch.reconciled");
    }

    public void RecordEnrollmentCreated(JourneyTriggerType triggerType) =>
        _enrollmentsCreated.Add(1, new KeyValuePair<string, object?>("trigger_type", triggerType.ToString()));

    public void RecordStepExecuted(JourneyNodeType nodeType, JourneyStepOutcome outcome) =>
        _stepsExecuted.Add(
            1,
            new KeyValuePair<string, object?>("node_type", nodeType.ToString()),
            new KeyValuePair<string, object?>("outcome", outcome.ToString()));

    public void RecordEmailsQueued(int count) => _emailsQueued.Add(count);
    public void RecordOrphanedLeaseReclaimed() => _orphanedLeasesReclaimed.Add(1);
    public void RecordDispatchReconciled(string outcome) =>
        _dispatchReconciliations.Add(1, new KeyValuePair<string, object?>("outcome", outcome));

    public void Dispose() => _meter.Dispose();
}
