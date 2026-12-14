namespace InboxHero.EmailSendingService.Infrastructure;

public sealed class AppConfigurationBootstrapHostedService(
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<AppConfigurationBootstrapHostedService> logger,
    IConfigurationRefresherProvider? refresherProvider = null) : BackgroundService
{
    public const string BootstrapDefaultsConfigKey = "AppConfiguration:BootstrapDefaults";

    public static bool ShouldBootstrapDefaults(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        return configuration.GetValue<bool?>(BootstrapDefaultsConfigKey) ?? environment.IsDevelopment();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connectionString = configuration.GetConnectionString(ResourceNames.AppConfiguration);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await SeedDefaultSettingsAsync(connectionString, stoppingToken);

        if (refresherProvider is not null)
        {
            await RunRefreshLoopAsync(refresherProvider, stoppingToken);
        }
    }

    private async Task SeedDefaultSettingsAsync(string connectionString, CancellationToken stoppingToken)
    {
        try
        {
            var clientOptions = new ConfigurationClientOptions();
            if (environment.IsDevelopment() &&
                connectionString.Contains("Anonymous=True", StringComparison.OrdinalIgnoreCase))
            {
                // Aspire's Azure App Configuration Emulator uses Anonymous=True and disables HMAC-SHA256.
                // Azure.Data.AppConfiguration's ConfigurationClient still attaches HMAC-SHA256 by default,
                // so strip the Authorization header right before transport when Anonymous=True is set.
                clientOptions.AddPolicy(new AnonymousAuthPolicy(), HttpPipelinePosition.BeforeTransport);
            }

            var client = new ConfigurationClient(connectionString, clientOptions);
            foreach (var setting in BuildDefaultSettings())
            {
                await SeedSettingAsync(client, setting, stoppingToken);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed during App Configuration initial bootstrap seeding");
        }
    }

    private async Task SeedSettingAsync(
        ConfigurationClient client,
        ConfigurationSetting setting,
        CancellationToken stoppingToken)
    {
        try
        {
            await client.AddConfigurationSettingAsync(setting, stoppingToken);
            logger.LogInformation("Seeded App Configuration setting: {Key}", setting.Key);
        }
        catch (Azure.RequestFailedException ex) when (ex.Status == 412)
        {
            // HTTP 412: Setting already exists; preserve persistent configuration
            logger.LogDebug(ex, "App Configuration setting {Key} already exists; preserving existing value", setting.Key);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to seed App Configuration setting: {Key}", setting.Key);
        }
    }

    private static ConfigurationSetting[] BuildDefaultSettings() =>
    [
        new FeatureFlagConfigurationSetting(FeatureFlags.SimulateEmailDelivery, isEnabled: false)
        {
            Description = "When enabled, skips Mailpit SMTP sockets and simulates ultra-fast email delivery (100k+ scale) while still rendering Fluid HTML and publishing Kafka events."
        },
        new FeatureFlagConfigurationSetting(FeatureFlags.SimulateEngagement, isEnabled: false)
        {
            Description = "When enabled alongside SimulateEmailDelivery, generates realistic simulated EmailOpened and LinkClicked analytics events."
        },
        new ConfigurationSetting("EmailSending:Simulation:SenderPoolSize", "250"),
        new ConfigurationSetting("EmailSending:Simulation:BatchSize", "1000"),
        new ConfigurationSetting("EmailSending:Simulation:LatencyMs", "0"),
        new ConfigurationSetting("EmailSending:Simulation:FailureRate", "0.02"),
        new ConfigurationSetting("EmailSending:Simulation:OpenRate", "0.35"),
        new ConfigurationSetting("EmailSending:Simulation:ClickRate", "0.12"),
        new ConfigurationSetting("EmailSending:SenderPoolSize", "50"),
        new ConfigurationSetting("EmailSending:BatchSize", "250"),
        new ConfigurationSetting("EmailSending:Sentinel", "1")
    ];

    private async Task RunRefreshLoopAsync(
        IConfigurationRefresherProvider provider,
        CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);

                foreach (var refresher in provider.Refreshers)
                {
                    await refresher.TryRefreshAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Transient error refreshing Azure App Configuration");
            }
        }
    }

    private sealed class AnonymousAuthPolicy : HttpPipelineSynchronousPolicy
    {
        public override void OnSendingRequest(HttpMessage message) =>
            message.Request.Headers.Remove("Authorization");
    }
}
