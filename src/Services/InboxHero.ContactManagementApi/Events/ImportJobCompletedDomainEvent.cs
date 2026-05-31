namespace InboxHero.ContactManagementApi.Events;

/// <summary>
/// Raised when an import job transitions to <c>Completed</c>.
/// Carries final row counts so consumers can react without querying the job record.
/// Rides the <c>contact-events</c> Kafka topic via the Cosmos DB Outbox.
/// </summary>
public sealed record ImportJobCompletedDomainEvent(
    Guid TenantId,
    Guid JobId,
    string FileName,
    int TotalRows,
    int ProcessedRows,
    int SkippedRows,
    int ErrorCount,
    string? ErrorLogBlobPath,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public ImportJobCompletedDomainEvent(ImportJob job)
        : this(
            job.TenantId,
            job.Id,
            job.FileName,
            job.TotalRows,
            job.ProcessedRows,
            job.SkippedRows,
            job.ErrorCount,
            job.ErrorLogBlobPath,
            DateTime.UtcNow)
    { }

    // For deserialization
    [JsonConstructor]
    public ImportJobCompletedDomainEvent()
        : this(default, default, string.Empty, 0, 0, 0, 0, null, default) { }
}
