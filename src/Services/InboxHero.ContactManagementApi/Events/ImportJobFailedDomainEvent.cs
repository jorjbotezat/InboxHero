namespace InboxHero.ContactManagementApi.Events;

/// <summary>
/// Raised when an import job transitions to <c>Failed</c> due to an unhandled exception.
/// Rides the <c>contact-events</c> Kafka topic via the Cosmos DB Outbox.
/// </summary>
public sealed record ImportJobFailedDomainEvent(
    Guid TenantId,
    Guid JobId,
    string FileName,
    int TotalRows,
    int ProcessedRows,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public ImportJobFailedDomainEvent(ImportJob job)
        : this(
            job.TenantId,
            job.Id,
            job.FileName,
            job.TotalRows,
            job.ProcessedRows,
            DateTime.UtcNow)
    { }

    // For deserialization
    [JsonConstructor]
    public ImportJobFailedDomainEvent()
        : this(default, default, string.Empty, 0, 0, default) { }
}
