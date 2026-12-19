namespace InboxHero.AppHost.Tests;

public sealed class AppHostModelFixture : IAsyncLifetime
{
    private DistributedApplication? _app;

    public DistributedApplicationModel Model { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var appBuilder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.InboxHero_AppHost>(
            ["--environment", "Development", "--Gemini:Model", InboxHero.AppHost.Extensions.ResourceBuilderExtensions.DefaultGeminiModel]);

        _app = await appBuilder.BuildAsync();
        Model = _app.Services.GetRequiredService<DistributedApplicationModel>();
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}
