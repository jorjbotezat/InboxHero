namespace InboxHero.AnalyticsService.Domain;

public enum AnalyticsEventType
{
    EmailSent,
    EmailFailed,
    EmailHardBounced,
    EmailSoftBounced,
    EmailOpened,
    LinkClicked
}
