using InboxHero.Shared.Contracts.Journeys;

namespace InboxHero.CampaignService.Domain;

public sealed class JourneyInstance : AuditableEntity, IAggregateRoot
{
    private JourneyInstance() { }

    private JourneyInstance(
        Guid tenantId,
        Guid journeyId,
        Guid contactId,
        string contactEmail,
        string? contactFirstName,
        string? contactLastName,
        JourneyContactEventType triggeredBy,
        JourneyAction firstAction,
        DateTime startedAtUtc)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        if (journeyId == Guid.Empty)
        {
            throw new ArgumentException("JourneyId cannot be empty.", nameof(journeyId));
        }

        if (contactId == Guid.Empty)
        {
            throw new ArgumentException("ContactId cannot be empty.", nameof(contactId));
        }

        if (string.IsNullOrWhiteSpace(contactEmail))
        {
            throw new ArgumentException("ContactEmail cannot be null or empty.", nameof(contactEmail));
        }

        if (!new EmailAddressAttribute().IsValid(contactEmail))
        {
            throw new ArgumentException("ContactEmail must be a valid email address.", nameof(contactEmail));
        }

        TenantId = tenantId;
        JourneyId = journeyId;
        ContactId = contactId;
        ContactEmail = contactEmail.Trim();
        ContactFirstName = string.IsNullOrWhiteSpace(contactFirstName) ? null : contactFirstName.Trim();
        ContactLastName = string.IsNullOrWhiteSpace(contactLastName) ? null : contactLastName.Trim();
        TriggeredBy = triggeredBy;
        CurrentStep = firstAction.StepOrder;
        Status = JourneyInstanceStatus.EmailTriggered;
        StartedAt = startedAtUtc;

        AddDomainEvent(new JourneyInstanceCreatedDomainEvent(
            Id: Id,
            TenantId: TenantId,
            JourneyId: JourneyId,
            ContactId: ContactId,
            TriggeredBy: TriggeredBy,
            StartedAtUtc: StartedAt));

        AddDomainEvent(new JourneyEmailTriggeredEvent(
            TenantId: TenantId,
            JourneyId: JourneyId,
            JourneyInstanceId: Id,
            ContactId: ContactId,
            ContactEmail: ContactEmail,
            ContactFirstName: ContactFirstName,
            ContactLastName: ContactLastName,
            TemplateId: firstAction.TemplateId,
            FromName: firstAction.FromName,
            FromEmail: firstAction.FromEmail,
            Subject: firstAction.Subject,
            OccurredOnUtc: StartedAt));
    }

    public Guid JourneyId { get; private set; }
    public Guid ContactId { get; private set; }
    public string ContactEmail { get; private set; } = string.Empty;
    public string? ContactFirstName { get; private set; }
    public string? ContactLastName { get; private set; }
    public JourneyContactEventType TriggeredBy { get; private set; }
    public int CurrentStep { get; private set; }
    public JourneyInstanceStatus Status { get; private set; }
    public DateTime StartedAt { get; private set; }

    public static JourneyInstance StartFromContactEvent(
        Guid tenantId,
        Guid journeyId,
        Guid contactId,
        string contactEmail,
        string? contactFirstName,
        string? contactLastName,
        JourneyContactEventType triggeredBy,
        JourneyAction firstAction)
    {
        return new JourneyInstance(
            tenantId,
            journeyId,
            contactId,
            contactEmail,
            contactFirstName,
            contactLastName,
            triggeredBy,
            firstAction,
            DateTime.UtcNow);
    }
}
