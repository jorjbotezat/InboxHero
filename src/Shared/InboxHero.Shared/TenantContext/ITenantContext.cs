namespace InboxHero.Shared.TenantContext;

/// <summary>
/// Provides access to the current tenant identifier
/// </summary>
public interface ITenantContext
{
    /// <summary>
    /// Gets the current tenant ID
    /// </summary>
    Guid TenantId { get; }
}
