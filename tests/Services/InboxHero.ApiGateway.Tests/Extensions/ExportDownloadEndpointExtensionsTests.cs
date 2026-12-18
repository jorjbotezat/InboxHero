namespace InboxHero.ApiGateway.Tests.Extensions;

public sealed class ExportDownloadEndpointExtensionsTests
{
    [Fact]
    public async Task MapExportDownloadEndpoints_StreamsSignedBlobAndEnforcesRateLimiting()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ExportDownloadSigner.ConfigurationKey] = "test-signing-key-with-sufficient-length-for-hmac-sha256"
            })
            .Build();
        var signer = new ExportDownloadSigner(configuration);
        var blobStorage = Substitute.For<IExportBlobStorage>();

        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        const string area = "contacts";
        const string fileName = "contacts.csv";

        blobStorage.OpenReadAsync(
                area,
                tenantId,
                jobId,
                fileName,
                Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<Stream?>(
                new MemoryStream("id,email\n1,test@example.com\n"u8.ToArray())));

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddGatewayRateLimiting();
        builder.Services.AddSingleton(signer);
        builder.Services.AddSingleton(blobStorage);

        await using var app = builder.Build();
        app.UseRateLimiter();
        app.MapExportDownloadEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);

        var ct = TestContext.Current.CancellationToken;
        var downloadUrl = signer.BuildDownloadUrl(area, tenantId, jobId, fileName, TimeSpan.FromMinutes(5));
        var server = app.GetTestServer();

        var firstContext = await server.SendAsync(ctx =>
        {
            var uri = new Uri($"http://localhost{downloadUrl}");
            ctx.Request.Method = HttpMethods.Get;
            ctx.Request.Path = uri.AbsolutePath;
            ctx.Request.QueryString = new QueryString(uri.Query);
            ctx.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.5");
        }, ct);

        firstContext.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        firstContext.Response.ContentType.Should().StartWith("text/csv");

        for (var i = 1; i < GatewayRateLimitingExtensions.PublicDownloadsPermitLimit; i++)
        {
            var ctx = await server.SendAsync(c =>
            {
                c.Request.Method = HttpMethods.Get;
                c.Request.Path = $"/api/exports/{area}/{jobId}/download";
                c.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.5");
            }, ct);
            ctx.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
        }

        var rateLimited = await server.SendAsync(c =>
        {
            c.Request.Method = HttpMethods.Get;
            c.Request.Path = $"/api/exports/{area}/{jobId}/download";
            c.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.5");
        }, ct);

        rateLimited.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
    }
}
