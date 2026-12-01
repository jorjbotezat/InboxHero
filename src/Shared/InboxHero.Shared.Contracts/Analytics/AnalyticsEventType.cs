namespace InboxHero.Shared.Contracts.Analytics;

public enum AnalyticsEventType
{
    EmailSent,
    EmailFailed,
    EmailHardBounced,
    EmailSoftBounced,
    EmailOpened,
    LinkClicked
}
