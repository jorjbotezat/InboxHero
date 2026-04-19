namespace InboxHero.CampaignService.Domain;

public sealed class Campaign : AuditableEntity, IAggregateRoot
{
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
        TenantId = tenantId;
        Name = name;
        TemplateId = templateId;
        SegmentId = segmentId;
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
            Status: Status
        ));
    }

    public string Name { get; private set; } = default!;
    public Guid TemplateId { get; private set; }
    public Guid SegmentId { get; private set; }
    public string FromName { get; private set; } = default!;
    public string FromEmail { get; private set; } = default!;
    public string Subject { get; private set; } = default!;

    // Composite value object exposing FromName + FromEmail
    public FromEmailAddress From => new(FromName, FromEmail);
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

    private const string CacheContactsKeyPrefix = "campaign:contacts";
    private const string CachePendingContactsKeyPrefix = "campaign:contacts:pending";
    private const string CacheHtmlTemplateKeyPrefix = "campaign:htmltemplate";
    private const string CacheMetadataKeyPrefix = "campaign:metadata";
    private const string CacheLinksKeyPrefix = "campaign:links";
    private const string SegmentationKeyPrefix = "campaign:segmentation";

    public void Schedule(DateTime scheduledAt)
    {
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
            ScheduledAt: scheduledAt
        ));
    }

    public void Pause()
    {
        if (Status != CampaignStatus.Running)
        {
            throw new BadRequestException("Only running campaigns can be paused.");
        }

        Status = CampaignStatus.Paused;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignPausedDomainEvent(
            Id: Id,
            TenantId: TenantId
        ));
    }

    public void Resume()
    {
        if (Status != CampaignStatus.Paused)
        {
            throw new BadRequestException("Only paused campaigns can be resumed.");
        }

        Status = CampaignStatus.Running;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignResumedDomainEvent(
            Id: Id,
            TenantId: TenantId
        ));
    }

    public void Starting()
    {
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
            EmailsFailed: EmailsFailed
        ));
    }

    public void Cancel()
    {
        if (Status == CampaignStatus.Completed || Status == CampaignStatus.Cancelled)
        {
            throw new BadRequestException($"Cannot cancel campaign with status {Status}.");
        }

        Status = CampaignStatus.Cancelled;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignCancelledDomainEvent(
            Id: Id,
            TenantId: TenantId
        ));
    }

    public void Start()
    {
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
            CacheLinksKey: CacheLinksKey
        ));
    }

    public void Failed()
    {
        Status = CampaignStatus.Failed;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new CampaignFailedDomainEvent(
            Id: Id,
            TenantId: TenantId
        ));
    }
}
