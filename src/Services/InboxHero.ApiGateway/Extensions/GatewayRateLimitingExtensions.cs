namespace InboxHero.ApiGateway.Extensions;

public static class GatewayRateLimitingExtensions
{
    public const string PublicTrackingPolicy = "public-tracking";
    public const string PublicDownloadsPolicy = "public-downloads";
    public const string PublicImagesPolicy = "public-images";
    public const string PublicInvitationsPolicy = "public-invitations";

    public const int PublicTrackingPermitLimit = 120;
    public const int PublicDownloadsPermitLimit = 30;
    public const int PublicImagesPermitLimit = 120;
    public const int PublicInvitationsPermitLimit = 15;

    public static IServiceCollection AddGatewayRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            AddIpFixedWindowPolicy(options, PublicTrackingPolicy, PublicTrackingPermitLimit);
            AddIpFixedWindowPolicy(options, PublicDownloadsPolicy, PublicDownloadsPermitLimit);
            AddIpFixedWindowPolicy(options, PublicImagesPolicy, PublicImagesPermitLimit);
            AddIpFixedWindowPolicy(options, PublicInvitationsPolicy, PublicInvitationsPermitLimit);
        });

        return services;
    }

    private static void AddIpFixedWindowPolicy(RateLimiterOptions options, string policyName, int permitLimit)
    {
        options.AddPolicy(policyName, httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: GetClientIp(httpContext),
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                }));
    }

    private static string GetClientIp(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
