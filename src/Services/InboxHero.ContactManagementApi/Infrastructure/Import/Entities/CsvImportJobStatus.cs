namespace InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

public static class CsvImportJobStatus
{
    public const string Staged = "Staged";
    public const string Processing = "Processing";
    public const string AwaitingConflictResolution = "AwaitingConflictResolution";
    public const string Completed = "Completed";
    public const string Expired = "Expired";
    public const string Failed = "Failed";
}
