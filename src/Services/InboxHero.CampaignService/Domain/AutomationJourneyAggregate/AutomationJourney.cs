namespace InboxHero.CampaignService.Domain;

public sealed class AutomationJourney : AuditableEntity, IAggregateRoot
{
    private readonly List<JourneyAction> _actions = [];

    private AutomationJourney() { }

    public AutomationJourney(
        Guid tenantId,
        string name,
        TriggerDefinition triggerDefinition,
        IEnumerable<JourneyAction> actions)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        TenantId = tenantId;
        Name = ValidateName(name);
        TriggerDefinition = triggerDefinition;
        SegmentId = triggerDefinition.SegmentId;
        Status = JourneyStatus.Draft;

        ReplaceActions(actions);

        AddDomainEvent(new AutomationJourneyCreatedDomainEvent(
            Id: Id,
            TenantId: TenantId,
            Name: Name,
            SegmentId: TriggerDefinition.SegmentId,
            Status: Status));
    }

    public string Name { get; private set; } = string.Empty;
    public Guid SegmentId { get; private set; }
    public JourneyStatus Status { get; private set; }
    public TriggerDefinition TriggerDefinition { get; private set; }
    public IReadOnlyCollection<JourneyAction> Actions => _actions.AsReadOnly();

    public void Update(
        string name,
        TriggerDefinition triggerDefinition,
        IEnumerable<JourneyAction> actions)
    {
        if (Status == JourneyStatus.Active)
        {
            throw new BadRequestException("Pause the journey before updating it.");
        }

        Name = ValidateName(name);
        TriggerDefinition = triggerDefinition;
        SegmentId = triggerDefinition.SegmentId;
        ReplaceActions(actions);
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new AutomationJourneyUpdatedDomainEvent(
            Id: Id,
            TenantId: TenantId,
            Name: Name,
            SegmentId: TriggerDefinition.SegmentId,
            Status: Status));
    }

    public void Activate()
    {
        if (Status == JourneyStatus.Active)
        {
            throw new BadRequestException("Journey is already active.");
        }

        Status = JourneyStatus.Active;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new AutomationJourneyActivatedDomainEvent(
            Id: Id,
            TenantId: TenantId,
            ActivatedAtUtc: LastModifiedAt.Value));
    }

    public void Pause()
    {
        if (Status != JourneyStatus.Active)
        {
            throw new BadRequestException("Only active journeys can be paused.");
        }

        Status = JourneyStatus.Paused;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new AutomationJourneyPausedDomainEvent(
            Id: Id,
            TenantId: TenantId,
            PausedAtUtc: LastModifiedAt.Value));
    }

    public JourneyInstance CreateJourneyInstance(ContactCreatedIntegrationEvent contactEvent)
    {
        ArgumentNullException.ThrowIfNull(contactEvent);
        EnsureTenant(contactEvent.TenantId);

        return CreateJourneyInstance(
            contactId: contactEvent.Id,
            contactEmail: contactEvent.Email,
            contactFirstName: contactEvent.FirstName,
            contactLastName: contactEvent.LastName,
            triggeredBy: JourneyContactEventType.ContactCreated);
    }

    public JourneyInstance CreateJourneyInstance(ContactUpdatedIntegrationEvent contactEvent)
    {
        ArgumentNullException.ThrowIfNull(contactEvent);
        EnsureTenant(contactEvent.TenantId);

        return CreateJourneyInstance(
            contactId: contactEvent.Id,
            contactEmail: contactEvent.Email,
            contactFirstName: contactEvent.FirstName,
            contactLastName: contactEvent.LastName,
            triggeredBy: JourneyContactEventType.ContactUpdated);
    }

    private JourneyInstance CreateJourneyInstance(
        Guid contactId,
        string contactEmail,
        string? contactFirstName,
        string? contactLastName,
        JourneyContactEventType triggeredBy)
    {
        if (Status != JourneyStatus.Active)
        {
            throw new BadRequestException("Only active journeys can create journey instances.");
        }

        if (_actions.Count == 0)
        {
            throw new BadRequestException("Journey must have at least one action.");
        }

        var firstAction = _actions
            .OrderBy(action => action.StepOrder)
            .First();

        return JourneyInstance.StartFromContactEvent(
            tenantId: TenantId,
            journeyId: Id,
            contactId: contactId,
            contactEmail: contactEmail,
            contactFirstName: contactFirstName,
            contactLastName: contactLastName,
            triggeredBy: triggeredBy,
            firstAction: firstAction);
    }

    private void ReplaceActions(IEnumerable<JourneyAction> actions)
    {
        var newActions = (actions ?? throw new ArgumentNullException(nameof(actions))).ToList();
        if (newActions.Count == 0)
        {
            throw new ArgumentException("At least one journey action is required.", nameof(actions));
        }

        var duplicateStepOrder = newActions
            .GroupBy(action => action.StepOrder)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateStepOrder is not null)
        {
            throw new ArgumentException($"Duplicate step order '{duplicateStepOrder.Key}' is not allowed.", nameof(actions));
        }

        var orderedSteps = newActions
            .Select(action => action.StepOrder)
            .OrderBy(step => step)
            .ToList();

        for (var i = 0; i < orderedSteps.Count; i++)
        {
            var expectedStep = i + 1;
            if (orderedSteps[i] != expectedStep)
            {
                throw new ArgumentException(
                    $"Journey steps must be contiguous and start at 1. Missing step {expectedStep}.",
                    nameof(actions));
            }
        }

        _actions.Clear();
        _actions.AddRange(newActions.OrderBy(action => action.StepOrder));
    }

    private void EnsureTenant(Guid tenantId)
    {
        if (tenantId != TenantId)
        {
            throw new BadRequestException("Contact tenant does not match journey tenant.");
        }
    }

    private static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name cannot be null or empty.", nameof(name));
        }

        var normalizedName = name.Trim();
        if (normalizedName.Length > 200)
        {
            throw new ArgumentException("Name cannot exceed 200 characters.", nameof(name));
        }

        return normalizedName;
    }
}
