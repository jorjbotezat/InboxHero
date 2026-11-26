using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;

public sealed record ProcessStagedRowMessage(
    Guid TenantId,
    Guid JobId,
    CsvImportStagingEntity Row,
    DuplicateHandlingMode DuplicateMode,
    ContactSchema? Schema);
