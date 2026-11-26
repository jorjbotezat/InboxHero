namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed record StagedRowProcessOutcome(
    RowOutcome Outcome,
    string? ErrorMessage = null
);
