using Azure.Storage.Blobs;

using FluentAssertions;

using InboxHero.Shared.Exports;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using NSubstitute;

using Xunit;

namespace InboxHero.Shared.Tests.Exports;

public sealed class ExportServiceCollectionExtensionsTests
{
    [Fact]
    public void AddInboxHeroExports_RegistersSignerStorageCoordinatorAndCleanupWorker()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ExportDownloadSigner.ConfigurationKey] = "test-di-signing-material"
            })
            .Build();

        var blobServiceClient = Substitute.For<BlobServiceClient>();
        var containerClient = Substitute.For<BlobContainerClient>();
        blobServiceClient.GetBlobContainerClient(ExportBlobStorage.DefaultContainerName).Returns(containerClient);

        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddKeyedSingleton(ExportServiceCollectionExtensions.DefaultBlobConnectionName, blobServiceClient);
        services.AddInboxHeroExports(config, "contacts");

        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<ExportDownloadSigner>().Should().NotBeNull();
        provider.GetRequiredService<IExportBlobStorage>().Should().BeOfType<ExportBlobStorage>();
        provider.GetRequiredService<IExportJobCoordinator>().Should().BeOfType<ExportJobCoordinator>();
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
}
