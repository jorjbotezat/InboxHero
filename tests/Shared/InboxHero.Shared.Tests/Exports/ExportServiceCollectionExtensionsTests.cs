namespace InboxHero.Shared.Tests.Exports;

public sealed class ExportServiceCollectionExtensionsTests
{
    [Fact]
    public void AddInboxHeroExports_ByDefault_RegistersCoreServicesWithoutCleanupWorker()
    {
        var services = CreateServicesWithBlobClient(out var config);
        services.AddInboxHeroExports(config, "contacts");

        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<ExportDownloadSigner>().Should().NotBeNull();
        provider.GetRequiredService<IExportBlobStorage>().Should().BeOfType<ExportBlobStorage>();
        provider.GetRequiredService<IExportJobCoordinator>().Should().BeOfType<ExportJobCoordinator>();
        provider.GetServices<IHostedService>().Should().NotContain(s => s is ExpiredExportCleanupWorker);
    }

    [Fact]
    public void AddInboxHeroExports_WhenIncludeCleanupWorkerIsTrue_RegistersCleanupWorker()
    {
        var services = CreateServicesWithBlobClient(out var config);
        services.AddInboxHeroExports(config, "contacts", includeCleanupWorker: true);

        using var provider = services.BuildServiceProvider();

        provider.GetServices<IHostedService>().Should().ContainSingle(s => s is ExpiredExportCleanupWorker);
    }

    [Fact]
    public void AddInboxHeroExportGateway_RegistersSignerStorageAndCleanupWorker()
    {
        var services = CreateServicesWithBlobClient(out var config);
        services.AddInboxHeroExportGateway(config);

        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<ExportDownloadSigner>().Should().NotBeNull();
        provider.GetRequiredService<IExportBlobStorage>().Should().BeOfType<ExportBlobStorage>();
        provider.GetServices<IHostedService>().Should().ContainSingle(s => s is ExpiredExportCleanupWorker);
    }

    [Fact]
    public void AddInboxHeroExports_ThrowsWhenAreaIsEmpty()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().Build();

        var act = () => services.AddInboxHeroExports(config, " ");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddInboxHeroExports_InProductionWithoutSigningSecret_FailsWhenResolvingSigner()
    {
        var services = CreateServicesWithBlobClient(out var config, signingSecret: null);
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        services.AddSingleton(env);
        services.AddInboxHeroExports(config, "contacts");

        using var provider = services.BuildServiceProvider();
        var act = () => provider.GetRequiredService<ExportDownloadSigner>();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*{ExportDownloadSigner.ConfigurationKey}*");
    }

    [Fact]
    public void AddInboxHeroExports_InDevelopmentWithoutSigningSecret_ResolvesSignerWithDevFallback()
    {
        var services = CreateServicesWithBlobClient(out var config, signingSecret: null);
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Development);
        services.AddSingleton(env);
        services.AddInboxHeroExports(config, "contacts");

        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<ExportDownloadSigner>().Should().NotBeNull();
    }

    [Fact]
    public void AddInboxHeroExports_WhenRedisRegistered_WiresCoordinatorWithNormalizedArea()
    {
        var services = CreateServicesWithBlobClient(out var config);
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        var subscriber = Substitute.For<ISubscriber>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(db);
        redis.GetSubscriber(Arg.Any<object?>()).Returns(subscriber);

        services.AddSingleton(redis);
        services.AddInboxHeroExports(config, " /Contacts/ ");

        using var provider = services.BuildServiceProvider();
        var coordinator = provider.GetRequiredService<IExportJobCoordinator>();
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId, totalRows: 5);

        db.Received(1).StringSet(
            Arg.Is<RedisKey>(k => k.ToString() == $"inboxhero:exports:contacts:job:{tenantId:N}:{job.JobId:N}"),
            Arg.Any<RedisValue>(),
            Arg.Any<Expiration>(),
            Arg.Any<ValueCondition>(),
            Arg.Any<CommandFlags>());
    }

    [Fact]
    public void AddInboxHeroExports_ThrowsWhenNormalizedAreaIsEmpty()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().Build();

        var act = () => services.AddInboxHeroExports(config, "///");

        act.Should().Throw<ArgumentException>();
    }

    private static ServiceCollection CreateServicesWithBlobClient(
        out IConfiguration config,
        string? signingSecret = "test-di-signing-material")
    {
        var services = new ServiceCollection();
        var values = new Dictionary<string, string?>();
        if (signingSecret is not null)
        {
            values[ExportDownloadSigner.ConfigurationKey] = signingSecret;
        }

        config = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

        var blobServiceClient = Substitute.For<BlobServiceClient>();
        var containerClient = Substitute.For<BlobContainerClient>();
        blobServiceClient.GetBlobContainerClient(ExportBlobStorage.DefaultContainerName).Returns(containerClient);

        services.AddLogging();
        services.AddSingleton(config);
        services.AddKeyedSingleton(ExportServiceCollectionExtensions.DefaultBlobConnectionName, blobServiceClient);
        return services;
    }
}
