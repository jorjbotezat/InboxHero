namespace InboxHero.ContactManagementApi.Infrastructure.Elasticsearch;

internal sealed class ContactEventPayload
{
    public ContactElasticSearchDocument Contact { get; set; } = default!;

    public string ElastisearchId => $"{Contact?.TenantId:D}:{Contact?.Id:D}";
}

internal class ContactElasticSearchDocument
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Email { get; set; } = default!;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastModifiedAt { get; set; }
}
