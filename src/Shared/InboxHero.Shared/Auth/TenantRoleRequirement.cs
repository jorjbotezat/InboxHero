using Microsoft.AspNetCore.Authorization;

namespace InboxHero.Shared.Auth;

public sealed class TenantRoleRequirement(string role) : IAuthorizationRequirement
{
    public string Role { get; } = role;
}
