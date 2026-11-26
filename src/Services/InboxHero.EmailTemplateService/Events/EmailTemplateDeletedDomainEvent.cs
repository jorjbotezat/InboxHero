using System.Text.Json.Serialization;

using InboxHero.EmailTemplateService.Domain;
using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.EmailTemplateService.Events;

public sealed record EmailTemplateDeletedDomainEvent(
    Guid TenantId,
    Guid Id,
    DateTime? DeletedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public EmailTemplateDeletedDomainEvent(EmailTemplate template)
        : this(
            template.TenantId,
            template.Id,
            template.DeletedAt,
            DateTime.UtcNow)
    { }

    [JsonConstructor]
    public EmailTemplateDeletedDomainEvent() : this(Guid.Empty, Guid.Empty, null, default) { }
}
