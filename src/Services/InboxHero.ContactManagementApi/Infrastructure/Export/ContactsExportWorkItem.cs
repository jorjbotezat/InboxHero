namespace InboxHero.ContactManagementApi.Infrastructure.Export;

/// <summary>
/// Work item queued for asynchronous CSV export of a tenant's contacts.
/// </summary>
public sealed record ContactsExportWorkItem(Guid TenantId, Guid JobId);
