namespace InboxHero.CampaignService.Domain;

public sealed class Campaign : AuditableEntity, IAggregateRoot
{
    private const string JourneyStepMutationError = "Journey step campaigns are managed by their parent Journey.";
    private const string CacheContactsKeyPrefix = "campaign:contacts";
    private const string CachePendingContactsKeyPrefix = "campaign:contacts:pending";
    private const string CacheHtmlTemplateKeyPrefix = "campaign:htmltemplate";
    private const string CacheMetadataKeyPrefix = "campaign:metadata";
    private const string CacheLinksKeyPrefix = "campaign:links";
    private const string SegmentationKeyPrefix = "campaign:segmentation";

    private Campaign() { } // EF Core

    public Campaign(
        Guid tenantId,
        string name,
        Guid templateId,
        Guid segmentId,
        string fromName,
        string fromEmail,
        string subject)
    {
        if (segmentId == Guid.Empty)
        {
            throw new BadRequestException("SegmentId is required for broadcast campaigns.");
        }

        TenantId = tenantId;
        Name = name;
        TemplateId = templateId;
        SegmentId = segmentId;
        Kind = CampaignKind.Broadcast;
        FromName = fromName;
        FromEmail = fromEmail;
        Subject = subject;
        Status = CampaignStatus.Draft;

        AddDomainEvent(new CampaignCreatedDomainEvent(
            Id: Id,
            TenantId: TenantId,
            Name: Name,
            TemplateId: TemplateId,
            SegmentId: SegmentId,
            Status: Status));
    }

    public string Name { get; private set; } = default!;
    public Guid TemplateId { get; private set; }
    public Guid? SegmentId { get; private set; }
    public CampaignKind Kind { get; private set; } = CampaignKind.Broadcast;
    public Guid? JourneyId { get; private set; }
    public string FromName { get; private set; } = default!;
    public string FromEmail { get; private set; } = default!;
    public string Subject { get; private set; } = default!;
    public CampaignStatus Status { get; private set; }
    public DateTime? ScheduledAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    // Statistics
    public int TotalRecipients { get; private set; }
    public int EmailsSent { get; private set; }
    public int EmailsFailed { get; private set; }

    public string CacheContactsKey => $"{CacheContactsKeyPrefix}:{TenantId}:{Id}";
    public string CachePendingContactsKey => $"{CachePendingContactsKeyPrefix}:{TenantId}:{Id}";
    public string CacheHtmlTemplateKey => $"{CacheHtmlTemplateKeyPrefix}:{TenantId}:{Id}";
    public string CacheMetadataKey => $"{CacheMetadataKeyPrefix}:{TenantId}:{Id}";
    public string CacheLinksKey => $"{CacheLinksKeyPrefix}:{TenantId}:{Id}";
    public string CacheSegmentationKey => $"{SegmentationKeyPrefix}:{TenantId}:{SegmentId}";

    public static Campaign CreateJourneyStep(
        Guid tenantId,
        string name,
        Guid templateId,
        string fromName,
        string fromEmail,
        string subject,
        Guid? journeyId = null)
    {
        var campaign = new Campaign
        {
            TenantId = tenantId,
            Name = name,
            TemplateId = templateId,
            SegmentId = null,
            Kind = CampaignKind.JourneyStep,
            JourneyId = journeyId,
            FromName = fromName,
            FromEmail = fromEmail,
            Subject = subject,
            Status = CampaignStatus.Draft
        };

        campaign.AddDomainEvent(new CampaignCreatedDomainEvent(
            Id: campaign.Id,
            TenantId: campaign.TenantId,
            Name: campaign.Name,
            TemplateId: campaign.TemplateId,
            SegmentId: null,
            Status: campaign.Status));

        return campaign;
    }

    public void UpdateJourneyStep(
        string name,
        Guid templateId,
        string fromName,
        string fromEmail,
        string subject,
        Guid? journeyId)
    {
        EnsureJourneyStep();

        Name = name;
        TemplateId = templateId;
        FromName = fromName;
        FromEmail = fromEmail;
        Subject = subject;
        if (journeyId.HasValue && journeyId.Value != Guid.Empty)
        {
            JourneyId = journeyId;
        }

        LastModifiedAt = DateTime.UtcNow;
    }

    public void ActivateJourneyStep()
    {
        EnsureJourneyStep();

        if (Status == CampaignStatus.Running)
        {
            return;
        }

        Status = CampaignStatus.Running;
        LastModifiedAt = DateTime.UtcNow;
    }

    public void ArchiveJourneyStep()
    {
        EnsureJourneyStep();

        if (Status == CampaignStatus.Completed)
        {
            return;
        }

        Status = CampaignStatus.Completed;
        CompletedAt = DateTime.UtcNow;
        LastModifiedAt = DateTime.UtcNow;
    }

    public void IncrementStats(int totalRecipients, int emailsSent, int emailsFailed)
    {
        TotalRecipients += totalRecipients;
        EmailsSent += emailsSent;
        EmailsFailed += emailsFailed;
        LastModifiedAt = DateTime.UtcNow;
    }

    public void Schedule(DateTime scheduledAt)
    {
        EnsureBroadcast();

        if (Status != CampaignStatus.Draft)
        {
            throw new BadRequestException("Only draft campaigns can be scheduled.");
        }

        if (scheduledAt <= DateTime.UtcNow)
        {
            throw new BadRequestException("Scheduled time must be in the future.");
        }

        Status = CampaignStatus.Scheduled;
        ScheduledAt = scheduledAt;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignScheduledDomainEvent(
            Id: Id,
            TenantId: TenantId,
            ScheduledAt: scheduledAt));
    }

    public void Pause()
    {
        EnsureBroadcast();

        if (Status != CampaignStatus.Running)
        {
            throw new BadRequestException("Only running campaigns can be paused.");
        }

        Status = CampaignStatus.Paused;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignPausedDomainEvent(
            Id: Id,
            TenantId: TenantId));
    }

    public void Resume()
    {
        EnsureBroadcast();

        if (Status != CampaignStatus.Paused)
        {
            throw new BadRequestException("Only paused campaigns can be resumed.");
        }

        Status = CampaignStatus.Running;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignResumedDomainEvent(
            Id: Id,
            TenantId: TenantId));
    }

    public void Starting()
    {
        EnsureBroadcast();

        if (Status != CampaignStatus.Scheduled)
        {
            throw new BadRequestException("Only scheduled campaigns can be started.");
        }

        Status = CampaignStatus.Starting;
        LastModifiedAt = DateTime.UtcNow;
    }

    public void SetStats(int totalRecipients, int emailsSent, int emailsFailed)
    {
        TotalRecipients = totalRecipients;
        EmailsSent = emailsSent;
        EmailsFailed = emailsFailed;
    }

    public void Complete()
    {
        EnsureBroadcast();

        if (Status != CampaignStatus.Running)
        {
            throw new BadRequestException("Only running campaigns can be completed.");
        }

        Status = CampaignStatus.Completed;
        CompletedAt = DateTime.UtcNow;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignCompletedDomainEvent(
            Id: Id,
            TenantId: TenantId,
            TotalRecipients: TotalRecipients,
            EmailsSent: EmailsSent,
            EmailsFailed: EmailsFailed));
    }

    public void Cancel()
    {
        EnsureBroadcast();

        if (Status is CampaignStatus.Completed or CampaignStatus.Cancelled)
        {
            throw new BadRequestException($"Cannot cancel campaign with status {Status}.");
        }

        Status = CampaignStatus.Cancelled;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignCancelledDomainEvent(
            Id: Id,
            TenantId: TenantId));
    }

    public void Start()
    {
        EnsureBroadcast();

        if (Status != CampaignStatus.Starting)
        {
            throw new BadRequestException("Cannot start a campaign that is not in the starting state.");
        }

        Status = CampaignStatus.Running;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignStartedDomainEvent(
            Id: Id,
            TenantId: TenantId,
            CacheMetadataKey: CacheMetadataKey,
            CacheContactsKey: CacheContactsKey,
            CacheContactsPendingKey: CachePendingContactsKey,
            CacheSegmentedKey: CacheSegmentationKey,
            CacheHtmlTemplateKey: CacheHtmlTemplateKey,
            CacheLinksKey: CacheLinksKey));
    }

    public void Failed()
    {
        Status = CampaignStatus.Failed;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignFailedDomainEvent(
            Id: Id,
            TenantId: TenantId));
    }

    private void EnsureBroadcast()
    {
        if (Kind == CampaignKind.JourneyStep)
        {
            throw new BadRequestException(JourneyStepMutationError);
        }
    }

    private void EnsureJourneyStep()
    {
        if (Kind != CampaignKind.JourneyStep)
        {
            throw new BadRequestException("Operation is only valid for JourneyStep campaigns.");
        }
    }
}
