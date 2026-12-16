using InboxHero.Shared.Aspire;

using Microsoft.Extensions.Logging.Abstractions;

namespace InboxHero.EmailSendingService.Tests;

public sealed class AppConfigurationBootstrapHostedServiceTests
{
    [Theory]
    [InlineData("Development", null, true)]
    [InlineData("Production", null, false)]
    [InlineData("Staging", null, false)]
    [InlineData("Production", "true", true)]
    [InlineData("Development", "false", false)]
    public void ShouldBootstrapDefaults_RespectsEnvironmentAndExplicitOverride(
        string environmentName,
        string? configuredValue,
        bool expected)
    {
        var values = new Dictionary<string, string?>();
        if (configuredValue is not null)
        {
            values[AppConfigurationBootstrapHostedService.BootstrapDefaultsConfigKey] = configuredValue;
        }

        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(environmentName);

        AppConfigurationBootstrapHostedService.ShouldBootstrapDefaults(config, env)
            .Should().Be(expected);
    }

    [Fact]
    public async Task ExecuteAsync_ReturnsImmediately_WhenConnectionStringMissing()
    {
        var config = new ConfigurationBuilder().Build();
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns("Development");

        using var service = new AppConfigurationBootstrapHostedService(
            config,
            env,
            NullLogger<AppConfigurationBootstrapHostedService>.Instance);

        await service.StartAsync(TestContext.Current.CancellationToken);
        service.ExecuteTask.Should().NotBeNull();
        await service.ExecuteTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        service.ExecuteTask.IsCompletedSuccessfully.Should().BeTrue();
        await service.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExecuteAsync_HandlesSeedFailureGracefully_InDevelopmentWithAnonymousEmulator()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{ResourceNames.AppConfiguration}"] = "Anonymous=True;Invalid=ConnectionString"
            })
            .Build();
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns("Development");

        using var service = new AppConfigurationBootstrapHostedService(
            config,
            env,
            NullLogger<AppConfigurationBootstrapHostedService>.Instance);

        await service.StartAsync(TestContext.Current.CancellationToken);
        service.ExecuteTask.Should().NotBeNull();
        await service.ExecuteTask.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.ExecuteTask.IsCompletedSuccessfully.Should().BeTrue();
        await service.StopAsync(TestContext.Current.CancellationToken);
    }
}
