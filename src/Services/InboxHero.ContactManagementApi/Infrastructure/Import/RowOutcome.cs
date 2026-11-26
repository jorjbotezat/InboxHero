namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public enum RowOutcome
{
    Created,
    Updated,
    Skipped,
    Conflict,
    Failed
}
