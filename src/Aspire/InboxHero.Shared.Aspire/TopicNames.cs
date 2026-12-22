namespace InboxHero.Shared.Aspire;

/// <summary>
/// Kafka topic names shared between the Aspire AppHost and all services.
/// </summary>
public static class TopicNames
{
    public const string ContactEvents = "contact-events";
    public const string ContactEventsDlq = "contact-events-dlq";
    public const string ContactImportEvents = "contact-import-events";
    public const string ContactImportEventsDlq = "contact-import-events-dlq";

    public const string SegmentEvents = "segment-events";
    public const string SegmentEventsDlq = "segment-events-dlq";

    public const string TemplateEvents = "template-events";
    public const string TemplateEventsDlq = "template-events-dlq";

    public const string CampaignEvents = "campaigns-events";
    public const string CampaignEventsDlq = "campaigns-events-dlq";

    public const string AnalyticsEvents = "analytics-events";
    public const string AnalyticsEventsDlq = "analytics-events-dlq";

    public const string EmailEvents = "email-events";
    public const string EmailEventsDlq = "email-events-dlq";
    public const string EmailDeadLetter = "email-dead-letter";

    public const string JourneyEvents = "journey-events";
    public const string JourneyEventsDlq = "journey-events-dlq";
}
