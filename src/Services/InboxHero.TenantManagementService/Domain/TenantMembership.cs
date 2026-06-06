namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Represents a user's membership in a tenant with associated roles.
/// UserId is the Keycloak sub claim.
/// </summary>
public sealed class TenantMembership
{
    private static readonly HashSet<string> AllowedTenantRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        InboxHeroRoles.TenantOwner,
        InboxHeroRoles.CampaignManager,
        InboxHeroRoles.TemplateDesigner,
        InboxHeroRoles.ContactManager,
        InboxHeroRoles.Analyst
    };

    private string[] _roles = [];

    public Guid Id { get; private init; }
    public Guid TenantId { get; private init; }
    public string UserId { get; private init; } = string.Empty;
    public string UserEmail { get; private init; } = string.Empty;

    public IReadOnlyCollection<string> Roles
    {
        get => _roles;
        private set => _roles = value?.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];
    }

    /// <summary>Navigation — the tenant this membership belongs to.</summary>
    public Tenant? Tenant { get; private set; }

    /// <summary>EF Core parameterless constructor.</summary>
    private TenantMembership() { }

    public static TenantMembership Create(Guid tenantId, string userId, string userEmail, IReadOnlyCollection<string> roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userEmail);
        
        if (roles is null || roles.Count == 0)
        {
            throw new BadRequestException("Roles must not be null or empty. Provide at least one role.");
        }

        var distinctRoles = roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var invalidRoles = distinctRoles.Where(r => !AllowedTenantRoles.Contains(r)).ToArray();
        if (invalidRoles.Length > 0)
        {
            throw new BadRequestException($"Invalid roles: {string.Join(", ", invalidRoles)}. Allowed roles are: {string.Join(", ", AllowedTenantRoles.OrderBy(role => role, StringComparer.Ordinal))}");
        }

        return new TenantMembership
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            UserId = userId,
            UserEmail = userEmail,
            Roles = distinctRoles
        };
    }

    /// <summary>
    /// Creates a <see cref="TenantMembership"/> with an explicit, caller-supplied Id.
    /// Use this overload only when a stable, known Id is required (e.g. dev seed data).
    /// </summary>
    public static TenantMembership CreateWithId(Guid id, Guid tenantId, string userId, string userEmail, IReadOnlyCollection<string> roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userEmail);

        if (roles is null || roles.Count == 0)
        {
            throw new BadRequestException("Roles must not be null or empty. Provide at least one role.");
        }

        var distinctRoles = roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var invalidRoles = distinctRoles.Where(r => !AllowedTenantRoles.Contains(r)).ToArray();
        if (invalidRoles.Length > 0)
        {
            throw new BadRequestException($"Invalid roles: {string.Join(", ", invalidRoles)}. Allowed roles are: {string.Join(", ", AllowedTenantRoles.OrderBy(role => role, StringComparer.Ordinal))}");
        }

        return new TenantMembership
        {
            Id = id,
            TenantId = tenantId,
            UserId = userId,
            UserEmail = userEmail,
            Roles = distinctRoles
        };
    }

    public void UpdateRoles(IReadOnlyCollection<string> roles)
    {
        if (roles is null || roles.Count == 0)
        {
            throw new BadRequestException("Roles must not be null or empty. Provide at least one role.");
        }

        var distinctRoles = roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var invalidRoles = distinctRoles.Where(r => !AllowedTenantRoles.Contains(r)).ToArray();
        if (invalidRoles.Length > 0)
        {
            throw new BadRequestException($"Invalid roles: {string.Join(", ", invalidRoles)}. Allowed roles are: {string.Join(", ", AllowedTenantRoles.OrderBy(role => role, StringComparer.Ordinal))}");
        }

        Roles = distinctRoles;
    }
}
