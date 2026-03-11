namespace InboxHero.CampaignService.Events;

// Local copy of the shared-contract record — must be in this assembly so OutboxEventTypeResolver
// picks it up via RegisterFromAssembly. Type name matches what EmailSendingService publishes.
public record CampaignEmailsCompletedEvent : DomainEvent, IRequest
{
    public Guid CampaignId { get; init; }
    public Guid TenantId { get; init; }
    public int TotalRecipients { get; init; }
    public int EmailsSent { get; init; }
    public int EmailsFailed { get; init; }
    public DateTime CompletedAt { get; init; }
}
