namespace InboxHero.JourneyService.Domain;

public sealed class JourneyEnrollment
{
    private JourneyEnrollment() { } // EF Core

    public JourneyEnrollment(
        Guid tenantId,
        Guid journeyId,
        Guid journeyVersionId,
        int versionNumber,
        Guid contactId,
        int enrollmentNumber,
        string currentNodeId,
        DateTime enrolledAtUtc)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        JourneyId = journeyId;
        JourneyVersionId = journeyVersionId;
        VersionNumber = versionNumber;
        ContactId = contactId;
        EnrollmentNumber = enrollmentNumber;
        CurrentNodeId = currentNodeId;
        Status = JourneyEnrollmentStatus.Active;
        EnrolledAtUtc = enrolledAtUtc;
        ExitReason = JourneyExitReason.None;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid JourneyId { get; private set; }
    public Guid JourneyVersionId { get; private set; }
    public int VersionNumber { get; private set; }
    public Guid ContactId { get; private set; }
    public int EnrollmentNumber { get; private set; }
    public string CurrentNodeId { get; private set; } = default!;
    public JourneyEnrollmentStatus Status { get; private set; }
    public DateTime? NextWakeAtUtc { get; private set; }
    public DateTime? LeaseExpiresAtUtc { get; private set; }
    public Guid? ActiveDispatchBatchId { get; private set; }
    public int StepAttemptCount { get; private set; }
    public DateTime EnrolledAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public JourneyExitReason ExitReason { get; private set; }
    public string? LastError { get; private set; }

    public bool IsTerminal =>
        Status is JourneyEnrollmentStatus.Completed
            or JourneyEnrollmentStatus.Exited
            or JourneyEnrollmentStatus.Failed;

    public void AcquireLease(DateTime utcNow, TimeSpan leaseDuration)
    {
        Status = JourneyEnrollmentStatus.Processing;
        LeaseExpiresAtUtc = utcNow.Add(leaseDuration);
    }

    public void AdvanceToNode(string nextNodeId)
    {
        CurrentNodeId = nextNodeId;
        Status = JourneyEnrollmentStatus.Active;
        NextWakeAtUtc = null;
        LeaseExpiresAtUtc = null;
        ActiveDispatchBatchId = null;
        StepAttemptCount = 0;
        LastError = null;
    }

    public void EnterDelay(string delayNodeId, DateTime wakeAtUtc)
    {
        CurrentNodeId = delayNodeId;
        Status = JourneyEnrollmentStatus.Waiting;
        NextWakeAtUtc = wakeAtUtc;
        LeaseExpiresAtUtc = null;
        ActiveDispatchBatchId = null;
    }

    public void EnterAwaitingEmailDispatch(string emailNodeId, Guid batchId, DateTime reconciliationAtUtc)
    {
        CurrentNodeId = emailNodeId;
        Status = JourneyEnrollmentStatus.AwaitingEmailDispatch;
        ActiveDispatchBatchId = batchId;
        NextWakeAtUtc = reconciliationAtUtc;
        LeaseExpiresAtUtc = null;
        StepAttemptCount++;
    }

    public void Complete(DateTime utcNow)
    {
        Status = JourneyEnrollmentStatus.Completed;
        ExitReason = JourneyExitReason.Completed;
        CompletedAtUtc = utcNow;
        NextWakeAtUtc = null;
        LeaseExpiresAtUtc = null;
        ActiveDispatchBatchId = null;
    }

    public void Exit(JourneyExitReason reason, DateTime utcNow)
    {
        Status = JourneyEnrollmentStatus.Exited;
        ExitReason = reason;
        CompletedAtUtc = utcNow;
        NextWakeAtUtc = null;
        LeaseExpiresAtUtc = null;
        ActiveDispatchBatchId = null;
    }

    public void Fail(JourneyExitReason reason, string? error, DateTime utcNow)
    {
        Status = JourneyEnrollmentStatus.Failed;
        ExitReason = reason;
        LastError = error?.Length > 1000 ? error[..1000] : error;
        CompletedAtUtc = utcNow;
        NextWakeAtUtc = null;
        LeaseExpiresAtUtc = null;
        ActiveDispatchBatchId = null;
    }
}
