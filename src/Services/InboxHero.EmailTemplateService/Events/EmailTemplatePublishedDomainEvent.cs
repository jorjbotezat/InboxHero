using System.Text.Json.Serialization;

using InboxHero.EmailTemplateService.Domain;
using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.EmailTemplateService.Events;

public sealed record EmailTemplatePublishedDomainEvent(
    Guid TenantId,
    Guid Id,
    DateTime? PublishedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public EmailTemplatePublishedDomainEvent(EmailTemplate template)
        : this(
            template.TenantId,
            template.Id,
            template.PublishedAt,
            DateTime.UtcNow)
    { }

    [JsonConstructor]
    public EmailTemplatePublishedDomainEvent() : this(Guid.Empty, Guid.Empty, null, default) { }
}
