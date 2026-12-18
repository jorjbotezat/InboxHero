namespace InboxHero.Shared.Tests.Ef;

public sealed class DatabaseMigrationExtensionsTests
{
    [Theory]
    [InlineData(new[] { "--migrate" }, true)]
    [InlineData(new[] { "--MIGRATE" }, true)]
    [InlineData(new[] { "--urls", "http://localhost:5000", "--migrate" }, true)]
    [InlineData(new[] { "--urls", "http://localhost:5000" }, false)]
    [InlineData(new string[0], false)]
    public void IsMigrateOnlyInvocation_DetectsMigrateFlag(string[] args, bool expected)
    {
        var result = DatabaseMigrationExtensions.IsMigrateOnlyInvocation(args);

        result.Should().Be(expected);
    }

    [Fact]
    public void ShouldRunMigrations_ReturnsTrue_InDevelopment()
    {
        var config = BuildConfig(runMigrationsOnStartup: null);
        var env = CreateEnvironment(Environments.Development);

        DatabaseMigrationExtensions.ShouldRunMigrations(config, env, []).Should().BeTrue();
    }

    [Fact]
    public void ShouldRunMigrations_ReturnsTrue_WhenConfigFlagIsTrueInProduction()
    {
        var config = BuildConfig(runMigrationsOnStartup: "true");
        var env = CreateEnvironment(Environments.Production);

        DatabaseMigrationExtensions.ShouldRunMigrations(config, env, []).Should().BeTrue();
    }

    [Fact]
    public void ShouldRunMigrations_ReturnsTrue_WhenMigrateArgProvidedInProduction()
    {
        var config = BuildConfig(runMigrationsOnStartup: "false");
        var env = CreateEnvironment(Environments.Production);

        DatabaseMigrationExtensions.ShouldRunMigrations(config, env, ["--migrate"]).Should().BeTrue();
    }

    [Fact]
    public void ShouldRunMigrations_ReturnsFalse_InProductionWithoutFlagOrArg()
    {
        var config = BuildConfig(runMigrationsOnStartup: "false");
        var env = CreateEnvironment(Environments.Production);

        DatabaseMigrationExtensions.ShouldRunMigrations(config, env, []).Should().BeFalse();
    }

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_SkipsInProduction_WhenNotEnabled()
    {
        await using var app = BuildTestApp(Environments.Production, runMigrationsOnStartup: false);
        var callbackInvoked = false;

        var shouldExit = await app.EnsureDatabaseCreatedAsync<TestMigrationDbContext>(
            [],
            (_, _) =>
            {
                callbackInvoked = true;
                return Task.CompletedTask;
            },
            TestContext.Current.CancellationToken);

        shouldExit.Should().BeFalse();
        callbackInvoked.Should().BeFalse();
    }

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_RunsCallbackAndReturnsTrue_WhenMigrateArgPassed()
    {
        await using var app = BuildTestApp(Environments.Production, runMigrationsOnStartup: false);
        var callbackInvoked = false;

        var shouldExit = await app.EnsureDatabaseCreatedAsync<TestMigrationDbContext>(
            ["--migrate"],
            (_, _) =>
            {
                callbackInvoked = true;
                return Task.CompletedTask;
            },
            TestContext.Current.CancellationToken);

        shouldExit.Should().BeTrue();
        callbackInvoked.Should().BeTrue();
    }

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_ReturnsFalse_InDevelopmentWithoutMigrateArg()
    {
        await using var app = BuildTestApp(Environments.Development, runMigrationsOnStartup: false);
        var callbackInvoked = false;

        var shouldExit = await app.EnsureDatabaseCreatedAsync<TestMigrationDbContext>(
            [],
            (_, _) =>
            {
                callbackInvoked = true;
                return Task.CompletedTask;
            },
            TestContext.Current.CancellationToken);

        shouldExit.Should().BeFalse();
        callbackInvoked.Should().BeTrue();
    }

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_RethrowsOnFailure_NeverSwallows()
    {
        await using var app = BuildTestApp(Environments.Production, runMigrationsOnStartup: true);

        var act = () => app.EnsureDatabaseCreatedAsync<TestMigrationDbContext>(
            [],
            (_, _) => throw new InvalidOperationException("Seed failure"),
            TestContext.Current.CancellationToken);

        var exception = await act.Should().ThrowAsync<InvalidOperationException>();
        exception.Which.InnerException.Should().BeOfType<InvalidOperationException>()
            .Which.Message.Should().Be("Seed failure");
    }

    [Fact]
    public async Task ApplyMigrationsAsync_RethrowsOnFailure_NeverSwallows()
    {
        await using var app = BuildTestApp(Environments.Production, runMigrationsOnStartup: false);

        var act = () => app.ApplyMigrationsAsync<TestMigrationDbContext>(
            ["--migrate"],
            cancellationToken: TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private static WebApplication BuildTestApp(string environmentName, bool runMigrationsOnStartup)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environmentName
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [DatabaseMigrationExtensions.RunMigrationsOnStartupKey] = runMigrationsOnStartup.ToString()
        });
        builder.Services.AddDbContext<TestMigrationDbContext>(options =>
            options.UseInMemoryDatabase($"migration-tests-{Guid.NewGuid():N}"));

        return builder.Build();
    }

    private static IConfiguration BuildConfig(string? runMigrationsOnStartup)
    {
        var values = new Dictionary<string, string?>();
        if (runMigrationsOnStartup is not null)
        {
            values[DatabaseMigrationExtensions.RunMigrationsOnStartupKey] = runMigrationsOnStartup;
        }

        return new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
    }

    private static IHostEnvironment CreateEnvironment(string environmentName)
    {
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(environmentName);
        return env;
    }

    private sealed class TestMigrationDbContext(DbContextOptions<TestMigrationDbContext> options) : DbContext(options);
}
