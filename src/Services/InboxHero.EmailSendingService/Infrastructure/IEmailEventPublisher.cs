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
    /// Publishes a <see cref="CampaignEmailsCompletedEvent"/> to the <c>email-events</c> Kafka topic
    /// once all contacts in the campaign have been processed.
    /// </summary>
    Task PublishCampaignCompletedAsync(CampaignEmailsCompletedEvent evt, CancellationToken ct = default);

    /// <summary>
    /// Publishes a <see cref="CampaignFailedEvent"/> to the <c>email-events</c> Kafka topic
    /// when a campaign encounters a fatal processing error.
    /// </summary>
    Task PublishCampaignFailedAsync(CampaignFailedEvent evt, CancellationToken ct = default);

    /// <summary>
    /// Publishes a <see cref="JourneyBatchEmailsCompletedEvent"/> to the <c>email-events</c> Kafka topic
    /// once a micro-batch of JourneyStep emails finishes processing.
    /// </summary>
    Task PublishJourneyBatchCompletedAsync(JourneyBatchEmailsCompletedEvent evt, CancellationToken ct = default);
}
