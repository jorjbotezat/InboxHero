using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace InboxHero.Shared.TenantContext;

/// <summary>
/// Middleware that extracts tenant ID from the X-Tenant-Id header and sets it in the CurrentTenantContext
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

        if (!context.Request.Headers.TryGetValue(TenantIdHeader, out StringValues tenantIdValue))
        {
            _logger.LogWarning("Missing {HeaderName} header in request to {Path}", TenantIdHeader, context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new
            {
                Type = "https://httpstatuses.com/400",
                Title = "Bad Request",
                Status = StatusCodes.Status400BadRequest,
                Detail = $"Missing required header: {TenantIdHeader}",
                Instance = context.Request.Path.ToString()
            });
            return;
        }

        if (!Guid.TryParse(tenantIdValue.ToString(), out Guid tenantId) || tenantId == Guid.Empty)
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

        tenantContext.SetTenantId(tenantId);
        _logger.LogDebug("Tenant {TenantId} identified for request to {Path}", tenantId, context.Request.Path);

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
               path.StartsWithSegments("/api/t") ||
               path.StartsWithSegments("/api/images");   // public tracking endpoints — open pixel + click redirect
    }
}
