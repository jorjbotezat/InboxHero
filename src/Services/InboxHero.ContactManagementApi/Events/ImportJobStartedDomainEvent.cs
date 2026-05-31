namespace InboxHero.ContactManagementApi.Events;

/// <summary>
/// Raised when an import job transitions from <c>Uploaded</c> to <c>Processing</c>.
/// Rides the <c>contact-events</c> Kafka topic via the Cosmos DB Outbox.
/// </summary>
public sealed record ImportJobStartedDomainEvent(
    Guid TenantId,
    Guid JobId,
    string FileName,
    DuplicateStrategy DuplicateStrategy,
    Dictionary<string, string> ColumnMappings,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public ImportJobStartedDomainEvent(ImportJob job)
        : this(
            job.TenantId,
            job.Id,
            job.FileName,
            job.DuplicateStrategy,
            job.ColumnMappings,
            DateTime.UtcNow)
    { }

    // For deserialization
    [JsonConstructor]
    public ImportJobStartedDomainEvent()
        : this(default, default, string.Empty, default, [], default) { }
}
