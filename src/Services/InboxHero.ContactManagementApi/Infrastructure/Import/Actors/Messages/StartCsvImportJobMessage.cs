namespace InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;

public sealed record StartCsvImportJobMessage(Guid TenantId, Guid JobId);
