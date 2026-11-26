using System.Text.Json.Serialization;

using InboxHero.EmailTemplateService.Domain;
using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.EmailTemplateService.Events;

public sealed record EmailTemplateUpdatedDomainEvent(
    Guid TenantId,
    Guid Id,
    string Name,
    string? Subject,
    string? Description,
    DateTime? LastModifiedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public EmailTemplateUpdatedDomainEvent(EmailTemplate template)
        : this(
            template.TenantId,
            template.Id,
            template.Name,
            template.Subject,
            template.Description,
            template.LastModifiedAt,
            DateTime.UtcNow)
    { }

    [JsonConstructor]
    public EmailTemplateUpdatedDomainEvent() : this(Guid.Empty, Guid.Empty, string.Empty, null, null, null, default) { }
}
