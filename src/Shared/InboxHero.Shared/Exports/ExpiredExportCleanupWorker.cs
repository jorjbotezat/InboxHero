namespace InboxHero.Shared.Exports;

/// <summary>
/// Periodic background service that deletes expired export blobs from Azure Blob Storage.
/// </summary>
public sealed class ExpiredExportCleanupWorker : BackgroundService
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromHours(1);

    private readonly IExportBlobStorage _blobStorage;
    private readonly ILogger<ExpiredExportCleanupWorker> _logger;
    private readonly TimeSpan _interval;

    public ExpiredExportCleanupWorker(
        IExportBlobStorage blobStorage,
        ILogger<ExpiredExportCleanupWorker> logger,
        TimeSpan? interval = null)
    {
        _blobStorage = blobStorage ?? throw new ArgumentNullException(nameof(blobStorage));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _interval = interval ?? DefaultInterval;

        if (_interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), "Cleanup interval must be greater than zero.");
        }
    }

    public async Task<int> RunCleanupIterationAsync(CancellationToken cancellationToken)
    {
        var deleted = await _blobStorage.DeleteExpiredBlobsAsync(cancellationToken);
        if (deleted > 0)
        {
            _logger.LogInformation("Deleted {DeletedCount} expired export blob(s).", deleted);
        }

        return deleted;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await ExecuteIterationSafelyAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
    }

    private async Task ExecuteIterationSafelyAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RunCleanupIterationAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete expired export blobs.");
        }
    }
}
