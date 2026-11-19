using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public enum RowOutcome
{
    Created,
    Updated,
    Skipped,
    Conflict,
    Failed
}

public sealed record StagedRowProcessOutcome(
    RowOutcome Outcome,
    string? ErrorMessage = null
);

public interface ICsvImportRowProcessor
{
    Task<StagedRowProcessOutcome> ProcessRowAsync(
        Guid tenantId,
        CsvImportStagingEntity row,
        DuplicateHandlingMode duplicateMode,
        ContactSchema? schema,
        CancellationToken cancellationToken = default);
}
