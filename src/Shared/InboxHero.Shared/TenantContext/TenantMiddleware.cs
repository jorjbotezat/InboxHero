namespace InboxHero.Shared.TenantContext;

public sealed class TenantMiddleware(RequestDelegate next, ILogger<TenantMiddleware> logger)
{
    private readonly RequestDelegate _next = next;
    private readonly ILogger<TenantMiddleware> _logger = logger;

    private static readonly JsonSerializerOptions _jsonSerializerOptions = new() { PropertyNameCaseInsensitive = true };

    private const string TenantIdHeader = "X-Tenant-Id";

    public async Task InvokeAsync(HttpContext context, CurrentTenantContext tenantContext)
    {
        if (ShouldSkip(context))
        {
            await _next(context);
            return;
        }

        // PlatformAdmin bypasses membership requirement but still needs tenant ID
        if (context.User.IsInRole(InboxHeroRoles.PlatformAdmin))
        {
            // Still resolve tenant ID from header if provided
            if (!context.Request.Headers.TryGetValue(TenantIdHeader, out StringValues headerValue) ||
                !Guid.TryParse(headerValue.ToString(), out var adminTenantId) || adminTenantId == Guid.Empty)
            {
                _logger.LogWarning("PlatformAdmin user {UserId} missing valid {HeaderName} header",
                    context.User.Identity!.Name, TenantIdHeader);
                await WriteBadRequestAsync(context, $"Missing or invalid {TenantIdHeader} header");
                return;
            }

            tenantContext.SetTenantId(adminTenantId);
            tenantContext.SetRoles([InboxHeroRoles.PlatformAdmin]);

            _logger.LogDebug("PlatformAdmin user {UserId} granted implicit access to tenant {TenantId}",
                context.User.Identity!.Name, adminTenantId);
            await _next(context);
            return;
        }

        var (membershipsSuccess, memberships) = await TryParseMembershipsAsync(context);
        if (!membershipsSuccess)
            return;

        var (tenantIdSuccess, tenantId) = await TryResolveTenantIdAsync(context, memberships!);
        if (!tenantIdSuccess)
            return;

        var (membershipSuccess, membership) = await TryValidateMembershipAsync(context, memberships!, tenantId);
        if (!membershipSuccess)
            return;

        tenantContext.SetTenantId(tenantId);
        
        // Strip PlatformAdmin from membership roles to prevent spoofing
        // PlatformAdmin should only come from top-level JWT role claim, not tenant membership
        var roles = (membership!.Roles ?? [])
            .Where(r => !r.Equals(InboxHeroRoles.PlatformAdmin, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        tenantContext.SetRoles(roles);

        _logger.LogDebug("Tenant {TenantId} identified for user {UserId} with roles: {Roles}",
            tenantId, context.User.Identity!.Name, string.Join(", ", roles));

        // Final guard: ensure TenantId was successfully set
        if (tenantContext.TenantId == Guid.Empty)
        {
            _logger.LogError("Tenant context resolution failed - TenantId is empty after resolution for user {UserId}",
                context.User.Identity!.Name);
            await WriteForbiddenAsync(context, "Unable to resolve tenant context");
            return;
        }

        await _next(context);
    }

    private static bool ShouldSkip(HttpContext context)
    {
        if (IsInfrastructureEndpoint(context.Request.Path) || IsGrpcRequest(context))
            return true;

        if (context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            return true;

        return false;
    }

    private async Task<(bool Success, List<MembershipClaim>? Memberships)> TryParseMembershipsAsync(HttpContext context)
    {
        // Check if user is authenticated before reading claims
        if (context.User?.Identity?.IsAuthenticated != true)
        {
            _logger.LogWarning("Unauthenticated request to {Path}", context.Request.Path);
            await WriteUnauthorizedAsync(context, "Authentication required");
            return (false, null);
        }

        var claimValue = context.User!.FindFirst("memberships")?.Value;
        if (string.IsNullOrWhiteSpace(claimValue))
        {
            _logger.LogWarning("User {UserId} has no memberships claim in JWT", context.User.Identity!.Name);
            await WriteForbiddenAsync(context, "User has no tenant memberships");
            return (false, null);
        }

        try
        {
            var memberships = JsonSerializer.Deserialize<List<MembershipClaim>>(
                claimValue,
                _jsonSerializerOptions);

            if (memberships is null || memberships.Count == 0)
            {
                _logger.LogWarning("User {UserId} has empty memberships array", context.User.Identity!.Name);
                await WriteForbiddenAsync(context, "User has no tenant memberships");
                return (false, null);
            }

            return (true, memberships);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Invalid memberships claim JSON for user {UserId}", context.User.Identity!.Name);
            await WriteForbiddenAsync(context, "User has invalid tenant memberships");
            return (false, null);
        }
    }

    private async Task<(bool Success, Guid TenantId)> TryResolveTenantIdAsync(HttpContext context, List<MembershipClaim> memberships)
    {
        if (!context.Request.Headers.TryGetValue(TenantIdHeader, out StringValues headerValue))
            return await TryAutoInjectTenantIdAsync(context, memberships);

        if (!Guid.TryParse(headerValue.ToString(), out var tenantId) || tenantId == Guid.Empty)
        {
            _logger.LogWarning("Invalid {HeaderName} header value: {Value} in request to {Path}",
                TenantIdHeader, headerValue, context.Request.Path);
            await WriteBadRequestAsync(context, $"Invalid {TenantIdHeader} header value. Must be a valid non-empty GUID.");
            return (false, Guid.Empty);
        }

        return (true, tenantId);
    }

    private async Task<(bool Success, Guid TenantId)> TryAutoInjectTenantIdAsync(HttpContext context, List<MembershipClaim> memberships)
    {
        if (memberships.Count != 1)
        {
            _logger.LogWarning("Missing {HeaderName} header for user {UserId} with {Count} memberships",
                TenantIdHeader, context.User.Identity!.Name, memberships.Count);
            await WriteBadRequestAsync(context, $"Missing required header: {TenantIdHeader}. User has access to multiple tenants.");
            return (false, Guid.Empty);
        }

        if (!Guid.TryParse(memberships[0].Tid, out var tenantId))
        {
            _logger.LogWarning("Invalid tenant ID in single membership: {TenantId}", memberships[0].Tid);
            await WriteForbiddenAsync(context, "Invalid tenant membership data");
            return (false, Guid.Empty);
        }

        if (tenantId == Guid.Empty)
        {
            _logger.LogWarning("Single membership contains empty GUID tenant ID for user {UserId}", context.User.Identity!.Name);
            await WriteForbiddenAsync(context, "Invalid tenant membership data");
            return (false, Guid.Empty);
        }

        _logger.LogDebug("Auto-injected tenant {TenantId} for user {UserId} (single membership)",
            tenantId, context.User.Identity!.Name);
        return (true, tenantId);
    }

    private async Task<(bool Success, MembershipClaim? Membership)> TryValidateMembershipAsync(HttpContext context, List<MembershipClaim> memberships, Guid tenantId)
    {
        var membership = memberships.FirstOrDefault(m => Guid.TryParse(m.Tid, out var tid) && tid == tenantId);

        if (membership is null)
        {
            _logger.LogWarning("User {UserId} attempted to access tenant {TenantId} without membership",
                context.User.Identity!.Name, tenantId);
            await WriteForbiddenAsync(context, $"User does not have access to tenant {tenantId}");
            return (false, null);
        }

        return (true, membership);
    }

    private static async Task WriteUnauthorizedAsync(HttpContext context, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(
            ProblemResponse(StatusCodes.Status401Unauthorized, "Unauthorized", detail, context.Request.Path),
            context.RequestAborted);
    }

    private static async Task WriteForbiddenAsync(HttpContext context, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(
            ProblemResponse(StatusCodes.Status403Forbidden, "Forbidden", detail, context.Request.Path),
            context.RequestAborted);
    }

    private static async Task WriteBadRequestAsync(HttpContext context, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(
            ProblemResponse(StatusCodes.Status400BadRequest, "Bad Request", detail, context.Request.Path),
            context.RequestAborted);
    }

    private static async Task WriteInternalErrorAsync(HttpContext context, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(
            ProblemResponse(StatusCodes.Status500InternalServerError, "Internal Server Error", detail, context.Request.Path),
            context.RequestAborted);
    }

    private static object ProblemResponse(int status, string title, string detail, PathString instance) => new
    {
        Type = $"https://httpstatuses.com/{status}",
        Title = title,
        Status = status,
        Detail = detail,
        Instance = instance.ToString()
    };

    private static bool IsGrpcRequest(HttpContext context) =>
        context.Request.ContentType?.StartsWith("application/grpc", StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsInfrastructureEndpoint(PathString path) =>
        path.StartsWithSegments("/health") ||
        path.StartsWithSegments("/alive") ||
        path.StartsWithSegments("/openapi") ||
        path.StartsWithSegments("/swagger") ||
        path.StartsWithSegments("/scalar") ||
        path.StartsWithSegments("/api/t") ||
        path.StartsWithSegments("/api/images");
}

