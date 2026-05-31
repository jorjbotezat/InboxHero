namespace InboxHero.ContactManagementApi.Infrastructure.DbContexts;

public sealed class ImportJobEntityTypeConfiguration : IEntityTypeConfiguration<ImportJob>
{
    public void Configure(EntityTypeBuilder<ImportJob> builder)
    {
        builder.ToContainer(ResourceNames.CosmosContainer.ImportJobs);
        builder.HasDefaultTimeToLive(-1);
        builder.HasKey(x => new { x.Id, x.TenantId });
        builder.HasPartitionKey(x => x.TenantId);

        builder.Property(x => x.Id).ToJsonProperty("id");
        builder.Property(x => x.TenantId).ToJsonProperty("tenantId");
        builder.Property(x => x.FileName).ToJsonProperty("fileName");
        builder.Property(x => x.BlobPath).ToJsonProperty("blobPath");
        builder.Property(x => x.DuplicateStrategy).ToJsonProperty("duplicateStrategy");
        builder.Property(x => x.Status).ToJsonProperty("status");
        builder.Property(x => x.ColumnMappings).ToJsonProperty("columnMappings");
        builder.Property(x => x.TotalRows).ToJsonProperty("totalRows");
        builder.Property(x => x.ProcessedRows).ToJsonProperty("processedRows");
        builder.Property(x => x.SkippedRows).ToJsonProperty("skippedRows");
        builder.Property(x => x.ErrorCount).ToJsonProperty("errorCount");
        builder.Property(x => x.ErrorLogBlobPath).ToJsonProperty("errorLogBlobPath");
        builder.Property(x => x.CreatedAt).ToJsonProperty("createdAt");
    }
}
