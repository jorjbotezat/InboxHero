namespace InboxHero.ApiGateway.Tests.Extensions;

public sealed class GatewayRateLimitingExtensionsTests
{
    [Theory]
    [InlineData(GatewayRateLimitingExtensions.PublicInvitationsPolicy, GatewayRateLimitingExtensions.PublicInvitationsPermitLimit)]
    [InlineData(GatewayRateLimitingExtensions.PublicDownloadsPolicy, GatewayRateLimitingExtensions.PublicDownloadsPermitLimit)]
    [InlineData(GatewayRateLimitingExtensions.PublicImagesPolicy, GatewayRateLimitingExtensions.PublicImagesPermitLimit)]
    [InlineData(GatewayRateLimitingExtensions.PublicTrackingPolicy, GatewayRateLimitingExtensions.PublicTrackingPermitLimit)]
    public async Task AddGatewayRateLimiting_EnforcesPerIpLimitAndReturns429(string policyName, int permitLimit)
    {
        await using var app = await CreateTestAppAsync(policyName);
        var server = app.GetTestServer();
        var ct = TestContext.Current.CancellationToken;

        for (var i = 0; i < permitLimit; i++)
        {
            var context = await SendWithIpAsync(server, "203.0.113.10", ct);
            context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        }

        var rejectedContext = await SendWithIpAsync(server, "203.0.113.10", ct);
        rejectedContext.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);

        var otherIpContext = await SendWithIpAsync(server, "203.0.113.20", ct);
        otherIpContext.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    private static async Task<WebApplication> CreateTestAppAsync(string policyName)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddGatewayRateLimiting();

        var app = builder.Build();
        app.UseRateLimiter();
        app.MapGet("/test", () => Results.Ok("ok")).RequireRateLimiting(policyName);

        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static Task<HttpContext> SendWithIpAsync(TestServer server, string ipAddress, CancellationToken cancellationToken) =>
        server.SendAsync(context =>
        {
            context.Request.Method = HttpMethods.Get;
            context.Request.Path = "/test";
            context.Connection.RemoteIpAddress = IPAddress.Parse(ipAddress);
        }, cancellationToken);
}
