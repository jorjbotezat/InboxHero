using System.Text.Json.Serialization;

using InboxHero.EmailTemplateService.Domain;
using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.EmailTemplateService.Events;

public sealed record EmailTemplateCreatedDomainEvent(
    Guid TenantId,
    Guid Id,
    string Name,
    string? Subject,
    string? Description,
    bool IsDraft,
    DateTime CreatedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public EmailTemplateCreatedDomainEvent(EmailTemplate template)
        : this(
            template.TenantId,
            template.Id,
            template.Name,
            template.Subject,
            template.Description,
            template.IsDraft,
            template.CreatedAt,
            DateTime.UtcNow)
    { }

    [JsonConstructor]
    public EmailTemplateCreatedDomainEvent() : this(Guid.Empty, Guid.Empty, string.Empty, null, null, true, default, default) { }
}
