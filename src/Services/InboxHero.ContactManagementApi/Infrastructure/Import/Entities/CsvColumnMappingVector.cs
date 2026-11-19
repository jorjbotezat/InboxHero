using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
using Pgvector;

namespace InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

public sealed class CsvColumnMappingVector
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Null for global seed mappings; set to a specific TenantId for tenant-learned mappings.
    /// </summary>
    public Guid? TenantId { get; set; }

    public string NormalizedHeader { get; set; } = string.Empty;

    public string RawHeaderExample { get; set; } = string.Empty;

    public CsvTargetFieldKind TargetKind { get; set; }

    public string TargetFieldName { get; set; } = string.Empty;

    public ContactFieldType? SuggestedFieldType { get; set; }

    public Vector Embedding { get; set; } = default!;

    public bool IsUserConfirmed { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
