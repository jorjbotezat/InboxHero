namespace InboxHero.Shared.TenantContext;

/// <summary>
/// Provides access to the current tenant identifier and roles
/// </summary>
public interface ITenantContext
{
    /// <summary>
    /// Gets the current tenant ID
    /// </summary>
    Guid TenantId { get; }

    /// <summary>
    /// Gets the roles for the current user in the current tenant
    /// </summary>
    IReadOnlyList<string> Roles { get; }
}
