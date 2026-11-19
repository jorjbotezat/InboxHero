using Azure;
using Azure.Data.Tables;

namespace InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

public sealed class CsvImportStagingEntity : ITableEntity
{
    public string PartitionKey { get; set; } = string.Empty;
    public string RowKey { get; set; } = string.Empty;
    public DateTimeOffset? Timestamp { get; set; }
    public ETag ETag { get; set; }

    public Guid TenantId { get; set; }
    public Guid JobId { get; set; }
    public int RowNumber { get; set; }
    public string Email { get; set; } = string.Empty;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Company { get; set; }
    public string? JobTitle { get; set; }
    public string? CustomFieldsJson { get; set; }
    public string Status { get; set; } = CsvImportStagingStatus.Pending;
    public Guid? ExistingContactId { get; set; }
    public string? ExistingContactSnapshotJson { get; set; }
    public string? ErrorMessage { get; set; }
}
