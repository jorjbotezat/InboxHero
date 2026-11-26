namespace InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

public static class CsvImportEntityKeys
{
    public static string JobPartitionKey(Guid tenantId) => tenantId.ToString("N");
    public static string JobRowKey(Guid jobId) => jobId.ToString("N");
    public static string StagingPartitionKey(Guid tenantId, Guid jobId) => $"{tenantId:N}_{jobId:N}";
    public static string StagingRowKey(int rowNumber) => rowNumber.ToString("D8");
}
