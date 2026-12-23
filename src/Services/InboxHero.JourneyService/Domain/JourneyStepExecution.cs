namespace InboxHero.JourneyService.Domain;

public sealed class JourneyStepExecution
{
    private JourneyStepExecution() { } // EF Core

    public JourneyStepExecution(
        Guid tenantId,
        Guid journeyId,
        Guid enrollmentId,
        Guid contactId,
        string nodeId,
        JourneyNodeType nodeType,
        JourneyStepOutcome outcome,
        DateTime occurredAtUtc)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        JourneyId = journeyId;
        EnrollmentId = enrollmentId;
        ContactId = contactId;
        NodeId = nodeId;
        NodeType = nodeType;
        Outcome = outcome;
        OccurredAtUtc = occurredAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid JourneyId { get; private set; }
    public Guid EnrollmentId { get; private set; }
    public Guid ContactId { get; private set; }
    public string NodeId { get; private set; } = default!;
    public JourneyNodeType NodeType { get; private set; }
    public JourneyStepOutcome Outcome { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
}
