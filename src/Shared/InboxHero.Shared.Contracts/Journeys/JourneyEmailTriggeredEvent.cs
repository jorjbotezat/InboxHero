using System.Text.Json.Serialization;

using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.Shared.Contracts.Journeys;

/// <summary>
/// Published to <c>journey-events</c> topic (via SQL Outbox) when a <see cref="JourneyInstance"/>
/// is created and needs its first action (email) dispatched by EmailSendingService.
/// </summary>
public sealed record JourneyEmailTriggeredEvent(
    Guid TenantId,
    Guid JourneyId,
    Guid JourneyInstanceId,
    Guid ContactId,
    string ContactEmail,
    string? ContactFirstName,
    string? ContactLastName,
    Guid TemplateId,
    string FromName,
    string FromEmail,
    string Subject,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    [JsonConstructor]
    public JourneyEmailTriggeredEvent()
        : this(default, default, default, default, string.Empty, null, null, default, string.Empty, string.Empty, string.Empty, default) { }
}
