namespace InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;

public sealed record ProcessStagedRowMessage(
    Guid TenantId,
    Guid JobId,
    CsvImportStagingEntity Row,
    DuplicateHandlingMode DuplicateMode,
    ContactSchema? Schema);
