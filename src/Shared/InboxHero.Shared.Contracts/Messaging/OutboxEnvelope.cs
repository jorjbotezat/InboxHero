namespace InboxHero.Shared.Contracts.Messaging;

/// <summary>
/// Shared Kafka message envelope used by all outbox producers and consumers.
/// </summary>
public sealed record OutboxEnvelope
{
    public required string Id { get; init; }
    public required string Type { get; init; }
    public required string Payload { get; init; }
    public Guid TenantId { get; init; }
    public DateTime OccurredOn { get; init; }

    /// <summary>
    /// Optional correlation ID for distributed tracing across services.
    /// </summary>
    public string? CorrelationId { get; init; }
}
