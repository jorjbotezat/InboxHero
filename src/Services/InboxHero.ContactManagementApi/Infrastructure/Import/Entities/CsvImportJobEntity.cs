using Azure;
using Azure.Data.Tables;

namespace InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

public static class CsvImportJobStatus
{
    public const string Staged = "Staged";
    public const string Processing = "Processing";
    public const string AwaitingConflictResolution = "AwaitingConflictResolution";
    public const string Completed = "Completed";
    public const string Failed = "Failed";
}

public static class CsvImportStagingStatus
{
    public const string Pending = "Pending";
    public const string Conflict = "Conflict";
    public const string Failed = "Failed";
}

public static class CsvImportEntityKeys
{
    public static string JobPartitionKey(Guid tenantId) => tenantId.ToString("N");
    public static string JobRowKey(Guid jobId) => jobId.ToString("N");
    public static string StagingPartitionKey(Guid tenantId, Guid jobId) => $"{tenantId:N}_{jobId:N}";
    public static string StagingRowKey(int rowNumber) => rowNumber.ToString("D8");
}

public sealed class CsvImportJobEntity : ITableEntity
{
    public string PartitionKey { get; set; } = string.Empty;
    public string RowKey { get; set; } = string.Empty;
    public DateTimeOffset? Timestamp { get; set; }
    public ETag ETag { get; set; }

    public Guid TenantId { get; set; }
    public Guid JobId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string Status { get; set; } = CsvImportJobStatus.Staged;
    public string DuplicateHandlingMode { get; set; } = string.Empty;
    public int TotalRows { get; set; }
    public int ProcessedRows { get; set; }
    public int CreatedCount { get; set; }
    public int UpdatedCount { get; set; }
    public int SkippedCount { get; set; }
    public int ConflictCount { get; set; }
    public int FailedCount { get; set; }
    public string ColumnMappingsJson { get; set; } = "[]";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; } = DateTimeOffset.UtcNow.AddDays(7);
    public string? ErrorMessage { get; set; }
}
