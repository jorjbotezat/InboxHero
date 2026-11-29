using Azure.Storage.Blobs;

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InboxHero.Shared.Exports;

/// <summary>
/// DI registration extensions for InboxHero asynchronous export infrastructure.
/// </summary>
public static class ExportServiceCollectionExtensions
{
    public const string DefaultBlobConnectionName = "inboxHero-export-storage";

    public static IServiceCollection AddInboxHeroExports(
        this IServiceCollection services,
        IConfiguration configuration,
        string area,
        bool includeCleanupWorker = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        if (string.IsNullOrWhiteSpace(area))
        {
            throw new ArgumentException("Export area cannot be empty.", nameof(area));
        }

        RegisterSharedExportCore(services, configuration, area);
        services.TryAddSingleton<IExportJobCoordinator, ExportJobCoordinator>();

        if (includeCleanupWorker)
        {
            services.AddHostedService<ExpiredExportCleanupWorker>();
        }

        return services;
    }

    public static IServiceCollection AddInboxHeroExportGateway(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        RegisterSharedExportCore(services, configuration, ExportBlobStorage.AllAreas);
        services.AddHostedService<ExpiredExportCleanupWorker>();

        return services;
    }

    private static void RegisterSharedExportCore(
        IServiceCollection services,
        IConfiguration configuration,
        string area)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ExportDownloadSigner>();
        services.TryAddSingleton<IExportBlobStorage>(sp =>
        {
            var blobClient = ResolveBlobServiceClient(sp, configuration);
            var timeProvider = sp.GetService<TimeProvider>() ?? TimeProvider.System;
            return new ExportBlobStorage(blobClient, area, timeProvider);
        });
    }

    private static BlobServiceClient ResolveBlobServiceClient(
        IServiceProvider serviceProvider,
        IConfiguration configuration)
    {
        var keyed = serviceProvider.GetKeyedService<BlobServiceClient>(DefaultBlobConnectionName);
        if (keyed is not null)
        {
            return keyed;
        }

        var connectionString = configuration.GetConnectionString(DefaultBlobConnectionName);
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            return new BlobServiceClient(connectionString);
        }

        return serviceProvider.GetRequiredService<BlobServiceClient>();
    }
}
