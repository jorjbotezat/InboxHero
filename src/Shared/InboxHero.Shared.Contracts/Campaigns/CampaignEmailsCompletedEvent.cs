using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.Shared.Contracts.Campaigns;

public sealed record CampaignEmailsCompletedEvent(
    Guid CampaignId,
    Guid TenantId,
    int TotalRecipients,
    int EmailsSent,
    int EmailsFailed,
    DateTime CompletedAt) : DomainEvent, IRequest;
