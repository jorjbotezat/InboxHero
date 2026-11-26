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
