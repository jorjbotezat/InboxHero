namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public interface ICsvImportRowProcessor
{
    Task<StagedRowProcessOutcome> ProcessRowAsync(
        Guid tenantId,
        CsvImportStagingEntity row,
        DuplicateHandlingMode duplicateMode,
        ContactSchema? schema,
        CancellationToken cancellationToken = default);
}
