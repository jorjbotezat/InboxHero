using System.Text.Json;
using InboxHero.Shared.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace InboxHero.Shared.TenantContext;

/// <summary>
/// Middleware that validates tenant membership from JWT claims and sets tenant context.
/// Extracts tenant ID from X-Tenant-Id header, validates against memberships claim,
/// and populates CurrentTenantContext with tenant ID and roles.
/// </summary>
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
        // Skip tenant validation for infrastructure endpoints
        if (IsInfrastructureEndpoint(context.Request.Path) || IsGrpcRequest(context))
        {
            await _next(context);
            return;
        }

        // Check if endpoint allows anonymous access
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            await _next(context);
            return;
        }

        // Skip if user is not authenticated
        if (context.User?.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        // Read memberships claim from JWT
        var membershipsClaimValue = context.User.FindFirst("memberships")?.Value;
        if (string.IsNullOrWhiteSpace(membershipsClaimValue))
        {
            _logger.LogWarning("User {UserId} has no memberships claim in JWT", context.User.Identity.Name);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                Type = "https://httpstatuses.com/403",
                Title = "Forbidden",
                Status = StatusCodes.Status403Forbidden,
                Detail = "User has no tenant memberships",
                Instance = context.Request.Path.ToString()
            });
            return;
        }

        // Deserialize memberships claim
        List<MembershipClaim>? memberships;
        try
        {
            memberships = JsonSerializer.Deserialize<List<MembershipClaim>>(
                membershipsClaimValue,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Failed to deserialize memberships claim for user {UserId}", context.User.Identity.Name);
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(new
            {
                Type = "https://httpstatuses.com/500",
                Title = "Internal Server Error",
                Status = StatusCodes.Status500InternalServerError,
                Detail = "Failed to parse user memberships",
                Instance = context.Request.Path.ToString()
            });
            return;
        }

        if (memberships is null || memberships.Count == 0)
        {
            _logger.LogWarning("User {UserId} has empty memberships array", context.User.Identity.Name);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                Type = "https://httpstatuses.com/403",
                Title = "Forbidden",
                Status = StatusCodes.Status403Forbidden,
                Detail = "User has no tenant memberships",
                Instance = context.Request.Path.ToString()
            });
            return;
        }

        // Extract X-Tenant-Id header
        Guid tenantId;
        if (!context.Request.Headers.TryGetValue(TenantIdHeader, out StringValues tenantIdValue))
        {
            // Auto-inject if user has exactly one membership
            if (memberships.Count == 1)
            {
                if (!Guid.TryParse(memberships[0].Tid, out tenantId))
                {
                    _logger.LogWarning("Invalid tenant ID in membership: {TenantId}", memberships[0].Tid);
                    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                    await context.Response.WriteAsJsonAsync(new
                    {
                        Type = "https://httpstatuses.com/500",
                        Title = "Internal Server Error",
                        Status = StatusCodes.Status500InternalServerError,
                        Detail = "Invalid tenant membership data",
                        Instance = context.Request.Path.ToString()
                    });
                    return;
                }

                _logger.LogDebug("Auto-injected tenant {TenantId} for user {UserId} with single membership",
                    tenantId, context.User.Identity.Name);
            }
            else
            {
                _logger.LogWarning("Missing {HeaderName} header for user {UserId} with {Count} memberships",
                    TenantIdHeader, context.User.Identity.Name, memberships.Count);
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsJsonAsync(new
                {
                    Type = "https://httpstatuses.com/400",
                    Title = "Bad Request",
                    Status = StatusCodes.Status400BadRequest,
                    Detail = $"Missing required header: {TenantIdHeader}. User has access to multiple tenants.",
                    Instance = context.Request.Path.ToString()
                });
                return;
            }
        }
        else
        {
            if (!Guid.TryParse(tenantIdValue.ToString(), out tenantId) || tenantId == Guid.Empty)
            {
                _logger.LogWarning("Invalid {HeaderName} header value: {TenantIdValue} in request to {Path}",
                    TenantIdHeader, tenantIdValue, context.Request.Path);
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsJsonAsync(new
                {
                    Type = "https://httpstatuses.com/400",
                    Title = "Bad Request",
                    Status = StatusCodes.Status400BadRequest,
                    Detail = $"Invalid {TenantIdHeader} header value. Must be a valid non-empty GUID.",
                    Instance = context.Request.Path.ToString()
                });
                return;
            }
        }

        // Validate user has membership for this tenant
        var membership = memberships.FirstOrDefault(m =>
            Guid.TryParse(m.Tid, out var tid) && tid == tenantId);

        if (membership is null)
        {
            _logger.LogWarning("User {UserId} attempted to access tenant {TenantId} without membership",
                context.User.Identity.Name, tenantId);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                Type = "https://httpstatuses.com/403",
                Title = "Forbidden",
                Status = StatusCodes.Status403Forbidden,
                Detail = $"User does not have access to tenant {tenantId}",
                Instance = context.Request.Path.ToString()
            });
            return;
        }

        // Populate tenant context
        tenantContext.SetTenantId(tenantId);
        tenantContext.SetRoles(membership.Roles ?? []);

        _logger.LogDebug("Tenant {TenantId} identified for user {UserId} with roles: {Roles}",
            tenantId, context.User.Identity.Name, string.Join(", ", membership.Roles ?? []));

        await _next(context);
    }

    private static bool IsGrpcRequest(HttpContext context)
    {
        return context.Request.ContentType?.StartsWith("application/grpc", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static bool IsInfrastructureEndpoint(PathString path)
    {
        return path.StartsWithSegments("/health") ||
               path.StartsWithSegments("/alive") ||
               path.StartsWithSegments("/openapi") ||
               path.StartsWithSegments("/swagger") ||
               path.StartsWithSegments("/scalar") ||
               path.StartsWithSegments("/t") ||      // public tracking endpoints — open pixel (/t/o) + click redirect (/t/c)
               path.StartsWithSegments("/api/images");   // public image serving
    }
}
