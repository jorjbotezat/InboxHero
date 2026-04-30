namespace InboxHero.Shared.Auth;

/// <summary>
/// Provides a way to resolve permissions from roles.
/// </summary>
public interface IPermissionProvider
{
    /// <summary>
    /// Checks if the given set of roles grants the specified permission.
    /// </summary>
    bool HasPermission(IEnumerable<string> roles, string permission);

    /// <summary>
    /// Gets all permissions granted by the given set of roles.
    /// </summary>
    IEnumerable<string> GetPermissions(IEnumerable<string> roles);
}
