namespace InboxHero.Shared.Auth;

/// <summary>
/// Authorization requirement that validates the user has the specified permission.
/// Permissions are resolved from roles using the registered <see cref="IPermissionProvider"/>.
/// </summary>
public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission ?? throw new ArgumentNullException(nameof(permission));
}
