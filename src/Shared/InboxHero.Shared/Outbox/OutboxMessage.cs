namespace InboxHero.Shared.Outbox;
public sealed class OutboxMessage
{
    /// <summary>
    /// 90 days in seconds. Applied to processed outbox messages in Cosmos DB.
    /// </summary>
    public const int DefaultTtlSeconds = 90 * 24 * 60 * 60;

    public Guid TenantId { get; set; }
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Type { get; set; } = default!;
    public string Payload { get; set; } = default!;
    public DateTime OccurredOn { get; set; } = DateTime.UtcNow;
    public bool Processed { get; set; } = false;

    /// <summary>
    /// UTC timestamp of when the message was successfully published.
    /// </summary>
    public DateTime? ProcessedOn { get; set; }

    /// <summary>
    /// Last error message if publishing failed. Null when healthy.
    /// </summary>
    public string? Error { get; set; }

    /// <summary>
    /// Number of times publishing has been attempted for this message.
    /// </summary>
    public int RetryCount { get; set; }

    /// <summary>
    /// Cosmos DB per-document TTL in seconds. Null means the document never expires.
    /// Set to <see cref="DefaultTtlSeconds"/> when the message is processed.
    /// </summary>
    public int? TimeToLive { get; set; }

    /// <summary>
    /// When set, indicates that a processor has claimed this message and will publish it
    /// before this timestamp. Other processors skip rows where this value is in the future.
    /// Cleared once the row is marked processed or after a publish failure.
    /// </summary>
    public DateTime? ProcessingLeaseExpiresAt { get; set; }
}
