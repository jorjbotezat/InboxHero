using System.Text.Json.Serialization;

namespace InboxHero.AzureFunctions.Models;

public sealed class OutboxMessageDocument
{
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

    // Cosmos stores Guid as string; STJ will parse to Guid
    [JsonPropertyName("tenantId")]
    public Guid TenantId { get; set; }
}
