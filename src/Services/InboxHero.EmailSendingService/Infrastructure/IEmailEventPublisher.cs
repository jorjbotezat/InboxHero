using InboxHero.Shared.Contracts.Analytics;

namespace InboxHero.EmailSendingService.Infrastructure;

public interface IEmailEventPublisher
{
    /// <summary>
    /// Publishes an <see cref="EmailSentEvent"/> to the <c>email-events</c> Kafka topic.
    /// </summary>
    Task PublishEmailSentAsync(EmailSentEvent evt, CancellationToken ct = default);

    /// <summary>
    /// Publishes an <see cref="EmailFailedEvent"/> to the <c>email-events</c> Kafka topic.
    /// </summary>
    Task PublishEmailFailedAsync(EmailFailedEvent evt, CancellationToken ct = default);

    /// <summary>
    /// Publishes a <see cref="CampaignEmailsCompletedEvent"/> to the <c>campaign-events</c> Kafka topic
    /// once all contacts in the campaign have been processed.
    /// </summary>
    Task PublishCampaignCompletedAsync(CampaignEmailsCompletedEvent evt, CancellationToken ct = default);

    /// <summary>
    /// Publishes an <see cref="AnalyticsEventIngested"/> to the <c>analytics-events</c> Kafka topic.
    /// </summary>
    Task PublishAnalyticsEventAsync(AnalyticsEventIngested evt, CancellationToken ct = default);
}
