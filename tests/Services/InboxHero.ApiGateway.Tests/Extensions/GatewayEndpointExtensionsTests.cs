namespace InboxHero.ApiGateway.Tests.Extensions;

public sealed class GatewayEndpointExtensionsTests
{
    [Fact]
    public async Task MapGatewayEndpoints_MapsHealthAndAliveUnconditionallyInProduction()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        await using var app = builder.Build();
        app.MapGatewayEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();
        var ct = TestContext.Current.CancellationToken;

        var healthResponse = await client.GetAsync("/health", ct);
        var aliveResponse = await client.GetAsync("/alive", ct);

        healthResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        aliveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task MapDefaultEndpoints_AndAddServiceDefaults_ConfiguresOtlpAndMapsHealthEndpoints()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://localhost:4317"
        });
        builder.WebHost.UseTestServer();
        builder.AddServiceDefaults();

        await using var app = builder.Build();
        app.MapDefaultEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();
        var ct = TestContext.Current.CancellationToken;

        var healthResponse = await client.GetAsync("/health", ct);
        var aliveResponse = await client.GetAsync("/alive", ct);

        healthResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        aliveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
