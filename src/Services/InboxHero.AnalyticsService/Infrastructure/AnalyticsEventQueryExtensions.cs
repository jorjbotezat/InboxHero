using InboxHero.AnalyticsService.Domain;

using Microsoft.EntityFrameworkCore;

namespace InboxHero.AnalyticsService.Infrastructure;

internal static class AnalyticsEventQueryExtensions
{
    public static async Task<AggregatedCounts> AggregateCountsAsync(
        this IQueryable<AnalyticsEvent> baseEvents,
        CancellationToken cancellationToken)
    {
        var emailsSent = await baseEvents.LongCountAsync(e => e.EventType == AnalyticsEventType.EmailSent, cancellationToken);
        var emailsFailed = await baseEvents.LongCountAsync(e => e.EventType == AnalyticsEventType.EmailFailed, cancellationToken);
        var emailsOpened = await baseEvents.LongCountAsync(e => e.EventType == AnalyticsEventType.EmailOpened, cancellationToken);
        var uniqueOpens = await baseEvents
            .Where(e => e.EventType == AnalyticsEventType.EmailOpened)
            .Select(e => e.ContactId)
            .Distinct()
            .LongCountAsync(cancellationToken);
        var totalClicks = await baseEvents.LongCountAsync(e => e.EventType == AnalyticsEventType.LinkClicked, cancellationToken);
        var uniqueClicks = await baseEvents
            .Where(e => e.EventType == AnalyticsEventType.LinkClicked)
            .Select(e => e.ContactId)
            .Distinct()
            .LongCountAsync(cancellationToken);

        return new AggregatedCounts(emailsSent, emailsFailed, emailsOpened, uniqueOpens, totalClicks, uniqueClicks);
    }
}
