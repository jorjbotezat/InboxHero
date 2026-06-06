namespace InboxHero.TenantManagementService.Infrastructure.Keycloak;

public static class MembershipAttributesBuilder
{
    private const string MembershipRolesAttributeName = "membershipRoles";

    public static Dictionary<string, string[]> MergeMembershipAttributes(
        KeycloakUser user,
        IReadOnlyCollection<TenantMembership> memberships)
    {
        var attributes = user.Attributes.ToDictionary(
            kvp => kvp.Key,
            kvp => kvp.Value.ToArray(),
            StringComparer.Ordinal);

        attributes[MembershipRolesAttributeName] = memberships
            .OrderBy(membership => membership.TenantId)
            .Select(membership => JsonSerializer.Serialize(new MembershipClaimValue(
                membership.TenantId,
                membership.Roles.ToArray())))
            .ToArray();

        return attributes;
    }

    public static string[] MergeRequiredActions(
        KeycloakUser user,
        params string[] actions)
    {
        return user.RequiredActions
            .Concat(actions)
            .Where(action => !string.IsNullOrWhiteSpace(action))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }
}

internal sealed record MembershipClaimValue(
    [property: JsonPropertyName("tid")] Guid TenantId,
    [property: JsonPropertyName("roles")] string[] Roles);
