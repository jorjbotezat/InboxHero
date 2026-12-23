namespace InboxHero.JourneyService.Domain;

public sealed class Journey : AuditableEntity, IAggregateRoot
{
    private Journey() { } // EF Core

    public Journey(
        Guid tenantId,
        string name,
        string? description,
        ReEnrollmentPolicy reEnrollmentPolicy,
        string draftDefinitionJson)
    {
        if (tenantId == Guid.Empty)
        {
            throw new BadRequestException("TenantId cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BadRequestException("Journey name is required.");
        }

        TenantId = tenantId;
        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Status = JourneyStatus.Draft;
        ReEnrollmentPolicy = reEnrollmentPolicy;
        DraftDefinitionJson = draftDefinitionJson;
    }

    public string Name { get; private set; } = default!;
    public string? Description { get; private set; }
    public JourneyStatus Status { get; private set; }
    public ReEnrollmentPolicy ReEnrollmentPolicy { get; private set; }
    public int? ActiveVersionNumber { get; private set; }
    public string DraftDefinitionJson { get; private set; } = default!;
    public DateTime? PublishedAt { get; private set; }
    public DateTime? StoppedAt { get; private set; }

    public void UpdateDraft(
        string name,
        string? description,
        ReEnrollmentPolicy reEnrollmentPolicy,
        string draftDefinitionJson)
    {
        if (Status == JourneyStatus.Stopped)
        {
            throw new BadRequestException("Stopped journeys cannot be edited.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BadRequestException("Journey name is required.");
        }

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        ReEnrollmentPolicy = reEnrollmentPolicy;
        DraftDefinitionJson = draftDefinitionJson;
        LastModifiedAt = DateTime.UtcNow;
    }

    public JourneyVersion Publish(JourneyGraphDefinition validatedGraph, string serializedGraphJson)
    {
        if (Status == JourneyStatus.Stopped)
        {
            throw new BadRequestException("Stopped journeys cannot be published.");
        }

        var trigger = validatedGraph.FindTriggerNode()
            ?? throw new BadRequestException("Journey graph must contain a Trigger node.");

        var nextVersion = (ActiveVersionNumber ?? 0) + 1;
        var now = DateTime.UtcNow;

        ActiveVersionNumber = nextVersion;
        DraftDefinitionJson = serializedGraphJson;
        Status = JourneyStatus.Active;
        PublishedAt ??= now;
        LastModifiedAt = now;

        return new JourneyVersion(
            TenantId,
            Id,
            nextVersion,
            trigger.TriggerType!.Value,
            trigger.SegmentId,
            trigger.CampaignId,
            trigger.EnrollExistingContactsOnActivation,
            trigger.Id,
            serializedGraphJson,
            now);
    }

    public void Pause()
    {
        if (Status != JourneyStatus.Active)
        {
            throw new BadRequestException("Only active journeys can be paused.");
        }

        Status = JourneyStatus.Paused;
        LastModifiedAt = DateTime.UtcNow;
    }

    public void Resume()
    {
        if (Status != JourneyStatus.Paused)
        {
            throw new BadRequestException("Only paused journeys can be resumed.");
        }

        Status = JourneyStatus.Active;
        LastModifiedAt = DateTime.UtcNow;
    }

    public void Stop()
    {
        if (Status == JourneyStatus.Stopped)
        {
            return;
        }

        Status = JourneyStatus.Stopped;
        StoppedAt = DateTime.UtcNow;
        LastModifiedAt = StoppedAt;
    }
}
