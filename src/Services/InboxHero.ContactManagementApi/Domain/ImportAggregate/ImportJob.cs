namespace InboxHero.ContactManagement.Domain.ImportAggregate;

public sealed class ImportJob : Entity, IAggregateRoot
{
    public string FileName { get; private set; } = string.Empty;
    public string BlobPath { get; private set; } = string.Empty;
    public DuplicateStrategy DuplicateStrategy { get; private set; }
    public ImportJobStatus Status { get; private set; }
    public Dictionary<string, string> ColumnMappings { get; private set; } = new();
    public int TotalRows { get; private set; }
    public int ProcessedRows { get; private set; }
    public int SkippedRows { get; private set; }
    public int ErrorCount { get; private set; }
    public string? ErrorLogBlobPath { get; private set; }
    public DateTime CreatedAt { get; private set; }

    // EF Core constructor
    private ImportJob() { }

    public ImportJob(Guid tenantId, string fileName, string blobPath)
    {
        TenantId = tenantId != Guid.Empty ? tenantId : throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        FileName = !string.IsNullOrWhiteSpace(fileName) ? fileName : throw new ArgumentException("FileName cannot be empty.", nameof(fileName));
        BlobPath = !string.IsNullOrWhiteSpace(blobPath) ? blobPath : throw new ArgumentException("BlobPath cannot be empty.", nameof(blobPath));
        Status = ImportJobStatus.Uploaded;
        CreatedAt = DateTime.UtcNow;
    }

    public void StartProcessing(Dictionary<string, string> columnMappings, DuplicateStrategy duplicateStrategy)
    {
        if (Status != ImportJobStatus.Uploaded)
        {
            throw new InvalidOperationException($"Cannot start processing a job with status {Status}.");
        }

        ColumnMappings = columnMappings;
        DuplicateStrategy = duplicateStrategy;
        Status = ImportJobStatus.Processing;
        AddDomainEvent(new ImportJobStartedDomainEvent(this));
    }

    public void UpdateProgress(int totalRows, int processedRows, int skippedRows, int errorCount)
    {
        TotalRows = totalRows;
        ProcessedRows = processedRows;
        SkippedRows = skippedRows;
        ErrorCount = errorCount;
    }

    public void Complete(string? errorLogBlobPath)
    {
        Status = ImportJobStatus.Completed;
        ErrorLogBlobPath = errorLogBlobPath;
        AddDomainEvent(new ImportJobCompletedDomainEvent(this));
    }

    public void Fail()
    {
        Status = ImportJobStatus.Failed;
        AddDomainEvent(new ImportJobFailedDomainEvent(this));
    }
}
