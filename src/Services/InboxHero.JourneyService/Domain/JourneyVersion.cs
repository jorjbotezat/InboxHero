namespace InboxHero.JourneyService.Domain;

public sealed class JourneyVersion
{
    private JourneyVersion() { } // EF Core

    public JourneyVersion(
        Guid tenantId,
        Guid journeyId,
        int versionNumber,
        JourneyTriggerType triggerType,
        Guid? triggerSegmentId,
        Guid? triggerCampaignId,
        bool enrollExistingOnActivation,
        string entryNodeId,
        string graphJson,
        DateTime publishedAt)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        JourneyId = journeyId;
        VersionNumber = versionNumber;
        TriggerType = triggerType;
        TriggerSegmentId = triggerSegmentId;
        TriggerCampaignId = triggerCampaignId;
        EnrollExistingOnActivation = enrollExistingOnActivation;
        EntryNodeId = entryNodeId;
        GraphJson = graphJson;
        PublishedAt = publishedAt;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid JourneyId { get; private set; }
    public int VersionNumber { get; private set; }
    public JourneyTriggerType TriggerType { get; private set; }
    public Guid? TriggerSegmentId { get; private set; }
    public Guid? TriggerCampaignId { get; private set; }
    public bool EnrollExistingOnActivation { get; private set; }
    public string EntryNodeId { get; private set; } = default!;
    public string GraphJson { get; private set; } = default!;
    public DateTime PublishedAt { get; private set; }
}
