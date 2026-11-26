using System.Runtime.InteropServices;

namespace InboxHero.AnalyticsService.Infrastructure;

public static class ContactEngagementAggregator
{
    public static ContactEngagementSummary Summarize(ReadOnlySpan<AnalyticsEvent> events)
    {
        DateTimeOffset? latestSent = null;
        DateTimeOffset? latestFailed = null;
        var openEvents = new List<AnalyticsEvent>();
        var clickEvents = new List<AnalyticsEvent>();

        foreach (var evt in events)
        {
            AccumulateEvent(evt, ref latestSent, ref latestFailed, openEvents, clickEvents);
        }

        openEvents.Sort(CompareByTimestamp);
        clickEvents.Sort(CompareByTimestamp);

        var (deliveryStatus, sentAt) = ResolveDelivery(latestSent, latestFailed);
        var clickedUrls = ExtractUniqueUrls(CollectionsMarshal.AsSpan(clickEvents));

        return new ContactEngagementSummary(
            DeliveryStatus: deliveryStatus,
            SentAt: sentAt,
            OpenEvents: openEvents,
            ClickEvents: clickEvents,
            FirstOpenedAt: openEvents.Count > 0 ? openEvents[0].Timestamp : null,
            LastOpenedAt: openEvents.Count > 0 ? openEvents[^1].Timestamp : null,
            LastClickedAt: clickEvents.Count > 0 ? clickEvents[^1].Timestamp : null,
            ClickedUrls: clickedUrls);
    }

    private static void AccumulateEvent(
        AnalyticsEvent evt,
        ref DateTimeOffset? latestSent,
        ref DateTimeOffset? latestFailed,
        List<AnalyticsEvent> openEvents,
        List<AnalyticsEvent> clickEvents)
    {
        switch (evt.EventType)
        {
            case AnalyticsEventType.EmailSent when latestSent is null || evt.Timestamp > latestSent:
                latestSent = evt.Timestamp;
                break;
            case AnalyticsEventType.EmailFailed when latestFailed is null || evt.Timestamp > latestFailed:
                latestFailed = evt.Timestamp;
                break;
            case AnalyticsEventType.EmailOpened:
                openEvents.Add(evt);
                break;
            case AnalyticsEventType.LinkClicked:
                clickEvents.Add(evt);
                break;
        }
    }

    private static (string DeliveryStatus, DateTimeOffset? SentAt) ResolveDelivery(
        DateTimeOffset? latestSent,
        DateTimeOffset? latestFailed)
    {
        if (latestSent.HasValue)
        {
            return ("Sent", latestSent);
        }

        return latestFailed.HasValue
            ? ("Failed", latestFailed)
            : ("Pending", null);
    }

    private static List<string> ExtractUniqueUrls(ReadOnlySpan<AnalyticsEvent> clickEvents)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var urls = new List<string>();
        foreach (var click in clickEvents)
        {
            if (!string.IsNullOrWhiteSpace(click.Url) && seen.Add(click.Url))
            {
                urls.Add(click.Url);
            }
        }

        return urls;
    }

    private static int CompareByTimestamp(AnalyticsEvent left, AnalyticsEvent right) =>
        left.Timestamp.CompareTo(right.Timestamp);
}
