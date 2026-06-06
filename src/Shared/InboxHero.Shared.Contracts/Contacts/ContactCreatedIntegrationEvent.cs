using System.Collections.Generic;
using System.Text.Json.Serialization;

using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.Shared.Contracts.Contacts;

/// <summary>
/// Integration event published to <c>contact-events</c> topic when a contact is created.
/// Used by downstream services (e.g. CampaignService) that cannot reference ContactManagementApi.
/// </summary>
public sealed record ContactCreatedIntegrationEvent(
    Guid TenantId,
    Guid Id,
    string Email,
    string? FirstName,
    string? LastName,
    string? PhoneNumber,
    string? Company,
    string? JobTitle,
    Dictionary<string, string?> CustomFields,
    DateTime CreatedAt,
    DateTime? LastModifiedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    [JsonConstructor]
    public ContactCreatedIntegrationEvent()
        : this(default, default, string.Empty, null, null, null, null, null, [], default, null, default) { }
}
