namespace InboxHero.AppHost.Tests;

public sealed class AppHostProductionEnvironmentTests
{
    [Fact]
    public async Task ProductionEnvironment_OmitsDevSeedCommandsAndAppliesConfiguredGeminiModel()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var appBuilder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.InboxHero_AppHost>(
            ["--environment", "Production", "--Gemini:Model", "gemini-2.5-pro"],
            cancellationToken);

        await using var app = await appBuilder.BuildAsync(cancellationToken);
        var model = app.Services.GetRequiredService<DistributedApplicationModel>();

        var tenantCommands = model.Resources
            .Single(r => r.Name == ResourceNames.Services.TenantManagementService)
            .Annotations.OfType<ResourceCommandAnnotation>()
            .Select(c => c.Name);

        var contactCommands = model.Resources
            .Single(r => r.Name == ResourceNames.Services.ContactManagementService)
            .Annotations.OfType<ResourceCommandAnnotation>()
            .Select(c => c.Name);

        var segmentCommands = model.Resources
            .Single(r => r.Name == ResourceNames.Services.SegmentationService)
            .Annotations.OfType<ResourceCommandAnnotation>()
            .Select(c => c.Name);

        var catalogCommands = model.Resources
            .Single(r => r.Name == ResourceNames.Services.TemplateCatalogService)
            .Annotations.OfType<ResourceCommandAnnotation>()
            .Select(c => c.DisplayName);

        tenantCommands.Should().NotContain("seed-demo-tenant-flow");
        contactCommands.Should().NotContain("seed-tenant-contacts");
        segmentCommands.Should().NotContain("seed-tenant-segments");
        catalogCommands.Should().Contain("Populate Template Catalog");

        var contactService = model.Resources.Single(r => r.Name == ResourceNames.Services.ContactManagementService);
        var env = await TestEnvironmentHelper.EvaluateEnvironmentAsync(contactService);

        env["Gemini__Model"].Should().Be("gemini-2.5-pro");
    }
}
