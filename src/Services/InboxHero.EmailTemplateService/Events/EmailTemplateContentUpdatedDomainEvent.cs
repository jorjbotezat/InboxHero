using System.Text.Json.Serialization;

using InboxHero.EmailTemplateService.Domain;
using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.EmailTemplateService.Events;

public sealed record EmailTemplateContentUpdatedDomainEvent(
    Guid TenantId,
    Guid Id,
    DateTime? LastModifiedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public EmailTemplateContentUpdatedDomainEvent(EmailTemplate template)
        : this(
            template.TenantId,
            template.Id,
            template.LastModifiedAt,
            DateTime.UtcNow)
    { }

    [JsonConstructor]
    public EmailTemplateContentUpdatedDomainEvent() : this(Guid.Empty, Guid.Empty, null, default) { }
}
