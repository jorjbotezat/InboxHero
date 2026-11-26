using InboxHero.ContactManagementApi.Features.Contacts.Import.ResolveConflicts;

namespace InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;

public sealed record ResolveCsvConflictsMessage(
    Guid TenantId,
    Guid JobId,
    IReadOnlyList<CsvConflictDecisionItem> Decisions,
    CsvConflictResolutionAction? ApplyToAllAction = null);
