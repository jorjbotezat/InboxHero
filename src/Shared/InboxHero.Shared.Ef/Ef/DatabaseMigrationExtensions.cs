namespace InboxHero.Shared.Ef;

public static class DatabaseMigrationExtensions
{
    public const string MigrateArgument = "--migrate";
    public const string RunMigrationsOnStartupKey = "Database:RunMigrationsOnStartup";

    public static bool IsMigrateOnlyInvocation(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        return args.Any(arg => string.Equals(arg, MigrateArgument, StringComparison.OrdinalIgnoreCase));
    }

    public static bool ShouldRunMigrations(
        IConfiguration configuration,
        IHostEnvironment environment,
        string[] args)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(args);

        return IsMigrateOnlyInvocation(args)
            || configuration.GetValue<bool>(RunMigrationsOnStartupKey)
            || environment.IsDevelopment();
    }

    public static Task<bool> ApplyMigrationsAsync<TDbContext>(
        this WebApplication app,
        string[] args,
        Func<IServiceProvider, CancellationToken, Task>? afterMigrateAsync = null,
        CancellationToken cancellationToken = default)
        where TDbContext : DbContext =>
        ExecuteDatabaseInitializationAsync<TDbContext>(
            app,
            args,
            "migrations",
            static (dbContext, ct) => dbContext.Database.MigrateAsync(ct),
            afterMigrateAsync,
            cancellationToken);

    public static Task<bool> EnsureDatabaseCreatedAsync<TDbContext>(
        this WebApplication app,
        string[] args,
        Func<IServiceProvider, CancellationToken, Task>? afterEnsureCreatedAsync = null,
        CancellationToken cancellationToken = default)
        where TDbContext : DbContext =>
        ExecuteDatabaseInitializationAsync<TDbContext>(
            app,
            args,
            "initialization",
            static (dbContext, ct) => dbContext.Database.EnsureCreatedAsync(ct),
            afterEnsureCreatedAsync,
            cancellationToken);

    private static async Task<bool> ExecuteDatabaseInitializationAsync<TDbContext>(
        WebApplication app,
        string[] args,
        string operationName,
        Func<TDbContext, CancellationToken, Task> initializeDatabaseAsync,
        Func<IServiceProvider, CancellationToken, Task>? afterInitializeAsync,
        CancellationToken cancellationToken)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(args);

        var configuration = app.Services.GetRequiredService<IConfiguration>();
        var environment = app.Services.GetRequiredService<IHostEnvironment>();

        if (!ShouldRunMigrations(configuration, environment, args))
        {
            return false;
        }

        using var scope = app.Services.CreateScope();
        var loggerFactory = scope.ServiceProvider.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger(typeof(DatabaseMigrationExtensions).FullName!);
        var dbContext = scope.ServiceProvider.GetRequiredService<TDbContext>();
        var contextName = typeof(TDbContext).Name;

        logger.LogInformation("Running database {Operation} for {DbContext}...", operationName, contextName);
        try
        {
            await initializeDatabaseAsync(dbContext, cancellationToken);
            logger.LogInformation("Database {Operation} completed successfully for {DbContext}.", operationName, contextName);

            if (afterInitializeAsync is not null)
            {
                await afterInitializeAsync(scope.ServiceProvider, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            logger.LogCritical(
                ex,
                "Database {Operation} failed for {DbContext}. Failing fast to prevent serving traffic against an unmigrated schema.",
                operationName,
                contextName);
            throw new InvalidOperationException($"Database {operationName} failed for {contextName}.", ex);
        }

        return IsMigrateOnlyInvocation(args);
    }
}
