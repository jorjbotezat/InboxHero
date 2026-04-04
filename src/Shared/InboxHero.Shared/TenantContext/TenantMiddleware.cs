namespace InboxHero.Shared.TenantContext;

public sealed class TenantMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TenantMiddleware> _logger;
    private const string TenantIdHeader = "X-Tenant-Id";

    public TenantMiddleware(RequestDelegate next, ILogger<TenantMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, CurrentTenantContext tenantContext)
    {
        if (ShouldSkip(context))
        {
            await _next(context);
            return;
        }

        if (!TryParseMemberships(context, out var memberships))
            return;

        if (!TryResolveTenantId(context, memberships!, out var tenantId))
            return;

        if (!TryValidateMembership(context, memberships!, tenantId, out var membership))
            return;

        tenantContext.SetTenantId(tenantId);
        tenantContext.SetRoles(membership!.Roles ?? []);

        _logger.LogDebug("Tenant {TenantId} identified for user {UserId} with roles: {Roles}",
            tenantId, context.User.Identity!.Name, string.Join(", ", membership.Roles ?? []));

        await _next(context);
    }

    private bool ShouldSkip(HttpContext context)
    {
        if (IsInfrastructureEndpoint(context.Request.Path) || IsGrpcRequest(context))
            return true;

        if (context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            return true;

        if (context.User?.Identity?.IsAuthenticated != true)
            return true;

        return false;
    }

    private bool TryParseMemberships(HttpContext context, out List<MembershipClaim>? memberships)
    {
        memberships = null;

        var claimValue = context.User!.FindFirst("memberships")?.Value;
        if (string.IsNullOrWhiteSpace(claimValue))
        {
            _logger.LogWarning("User {UserId} has no memberships claim in JWT", context.User.Identity!.Name);
            return WriteForbidden(context, "User has no tenant memberships");
        }

        try
        {
            memberships = JsonSerializer.Deserialize<List<MembershipClaim>>(
                claimValue,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Failed to deserialize memberships claim for user {UserId}", context.User.Identity!.Name);
            WriteInternalError(context, "Failed to parse user memberships");
            return false;
        }

        if (memberships is null || memberships.Count == 0)
        {
            _logger.LogWarning("User {UserId} has empty memberships array", context.User.Identity!.Name);
            return WriteForbidden(context, "User has no tenant memberships");
        }

        return true;
    }

    private bool TryResolveTenantId(HttpContext context, List<MembershipClaim> memberships, out Guid tenantId)
    {
        tenantId = Guid.Empty;

        if (!context.Request.Headers.TryGetValue(TenantIdHeader, out StringValues headerValue))
            return TryAutoInjectTenantId(context, memberships, out tenantId);

        if (!Guid.TryParse(headerValue.ToString(), out tenantId) || tenantId == Guid.Empty)
        {
            _logger.LogWarning("Invalid {HeaderName} header value: {Value} in request to {Path}",
                TenantIdHeader, headerValue, context.Request.Path);
            WriteBadRequest(context, $"Invalid {TenantIdHeader} header value. Must be a valid non-empty GUID.");
            return false;
        }

        return true;
    }

    private bool TryAutoInjectTenantId(HttpContext context, List<MembershipClaim> memberships, out Guid tenantId)
    {
        tenantId = Guid.Empty;

        if (memberships.Count != 1)
        {
            _logger.LogWarning("Missing {HeaderName} header for user {UserId} with {Count} memberships",
                TenantIdHeader, context.User.Identity!.Name, memberships.Count);
            WriteBadRequest(context, $"Missing required header: {TenantIdHeader}. User has access to multiple tenants.");
            return false;
        }

        if (!Guid.TryParse(memberships[0].Tid, out tenantId))
        {
            _logger.LogWarning("Invalid tenant ID in single membership: {TenantId}", memberships[0].Tid);
            WriteInternalError(context, "Invalid tenant membership data");
            return false;
        }

        _logger.LogDebug("Auto-injected tenant {TenantId} for user {UserId} (single membership)",
            tenantId, context.User.Identity!.Name);
        return true;
    }

    private bool TryValidateMembership(HttpContext context, List<MembershipClaim> memberships, Guid tenantId, out MembershipClaim? membership)
    {
        membership = memberships.FirstOrDefault(m => Guid.TryParse(m.Tid, out var tid) && tid == tenantId);

        if (membership is null)
        {
            _logger.LogWarning("User {UserId} attempted to access tenant {TenantId} without membership",
                context.User.Identity!.Name, tenantId);
            return WriteForbidden(context, $"User does not have access to tenant {tenantId}");
        }

        return true;
    }

    private bool WriteForbidden(HttpContext context, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.WriteAsJsonAsync(ProblemResponse(StatusCodes.Status403Forbidden, "Forbidden", detail, context.Request.Path));
        return false;
    }

    private void WriteBadRequest(HttpContext context, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        context.Response.WriteAsJsonAsync(ProblemResponse(StatusCodes.Status400BadRequest, "Bad Request", detail, context.Request.Path));
    }

    private void WriteInternalError(HttpContext context, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.WriteAsJsonAsync(ProblemResponse(StatusCodes.Status500InternalServerError, "Internal Server Error", detail, context.Request.Path));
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
        path.StartsWithSegments("/t") ||
        path.StartsWithSegments("/api/images");
}

