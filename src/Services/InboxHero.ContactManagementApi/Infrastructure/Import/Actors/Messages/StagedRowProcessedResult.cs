using Azure;

namespace InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;

public sealed record StagedRowProcessedResult(
    int RowNumber,
    string RowKey,
    ETag RowETag,
    string NormalizedEmail,
    RowOutcome Outcome,
    string? ErrorMessage = null);
