using System.Text.Json.Serialization;

namespace InboxHero.AzureFunctions.Models;

public sealed class OutboxMessageDocument
{
    /// <summary>
    /// 90 days in seconds. Applied to processed outbox documents.
    /// </summary>
    public const int DefaultTtlSeconds = 90 * 24 * 60 * 60;

    [JsonPropertyName("id")]
    public string Id { get; set; } = default!;

    [JsonPropertyName("type")]
    public string Type { get; set; } = default!;

    // Stored as raw JSON text in Cosmos
    [JsonPropertyName("payload")]
    public string Payload { get; set; } = default!;

    [JsonPropertyName("occurredOn")]
    public DateTime OccurredOn { get; set; }

    [JsonPropertyName("processed")]
    public bool Processed { get; set; }

    [JsonPropertyName("processedOn")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? ProcessedOn { get; set; }

    [JsonPropertyName("error")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Error { get; set; }

    [JsonPropertyName("retryCount")]
    public int RetryCount { get; set; }

    // Cosmos stores Guid as string; STJ will parse to Guid
    [JsonPropertyName("tenantId")]
    public Guid TenantId { get; set; }

    /// <summary>
    /// Cosmos DB per-document TTL in seconds.
    /// Null/absent = never expires; set to 90 days once processed.
    /// </summary>
    [JsonPropertyName("ttl")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TimeToLive { get; set; }
}
