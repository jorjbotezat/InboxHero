using Azure;
using InboxHero.ContactManagementApi.Features.Contacts.Import.ResolveConflicts;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;

public sealed record StartCsvImportJobMessage(Guid TenantId, Guid JobId);

public sealed record ProcessStagedRowMessage(
    Guid TenantId,
    Guid JobId,
    CsvImportStagingEntity Row,
    DuplicateHandlingMode DuplicateMode,
    ContactSchema? Schema);

public sealed record StagedRowProcessedResult(
    int RowNumber,
    string RowKey,
    ETag RowETag,
    string NormalizedEmail,
    RowOutcome Outcome,
    string? ErrorMessage = null);

public sealed record ResolveCsvConflictsMessage(
    Guid TenantId,
    Guid JobId,
    IReadOnlyList<CsvConflictDecisionItem> Decisions,
    CsvConflictResolutionAction? ApplyToAllAction = null);
