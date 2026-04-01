using MediatR;

namespace InboxHero.Shared.Contracts.Analytics;

public sealed record AnalyticsEventIngested(
    string Id,
    AnalyticsEventType EventType,
    Guid CampaignId,
    Guid ContactId,
    Guid TenantId,
    DateTimeOffset Timestamp,
    Guid? LinkId,
    string? Url,
    string? UserAgent,
    string? IpHash) : IRequest;
