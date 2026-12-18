namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class CampaignRecipientPersistenceWorker : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private const string CreateTempStageTableSql = """
        CREATE TEMP TABLE _stage_recipients (LIKE "CampaignRecipients" INCLUDING DEFAULTS) ON COMMIT DROP;
        """;

    private const string CopyToStageCommand = """
        COPY _stage_recipients ("Id", "CampaignId", "TenantId", "ContactId", "ContactContent", "CreatedAt") FROM STDIN (FORMAT BINARY)
        """;

    private const string MergeStageRecipientsSql = """
        INSERT INTO "CampaignRecipients" ("Id", "CampaignId", "TenantId", "ContactId", "ContactContent", "CreatedAt")
        SELECT "Id", "CampaignId", "TenantId", "ContactId", "ContactContent", "CreatedAt"
        FROM _stage_recipients
        ON CONFLICT ("CampaignId", "ContactId") DO NOTHING;
        """;

    private const string CountCampaignRecipientsSql = """
        SELECT COUNT(*)
        FROM "CampaignRecipients"
        WHERE "CampaignId" = @campaignId AND "TenantId" = @tenantId;
        """;

    private const string MarkRecipientsPersistedSql = """
        UPDATE "CampaignSnapshots"
        SET "RecipientCount" = @recipientCount,
            "RecipientsPersisted" = TRUE
        WHERE "CampaignId" = @campaignId AND "TenantId" = @tenantId;
        """;

    private readonly ICampaignRecipientPersistenceQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDatabase _redisDb;
    private readonly ILogger<CampaignRecipientPersistenceWorker> _logger;
    private readonly Func<AnalyticsDbContext, CancellationToken, Task<(DbConnection Connection, Func<Task> CloseAsync)>> _openConnectionAsync;
    private readonly Func<DbConnection, IEnumerable<RecipientStageRow>, CancellationToken, Task> _copyToStageAsync;

    public CampaignRecipientPersistenceWorker(
        ICampaignRecipientPersistenceQueue queue,
        IServiceScopeFactory scopeFactory,
        IConnectionMultiplexer redis,
        ILogger<CampaignRecipientPersistenceWorker> logger)
        : this(queue, scopeFactory, redis, logger, OpenDbConnectionAsync, CopyContactsWithNpgsqlAsync)
    {
    }

    internal CampaignRecipientPersistenceWorker(
        ICampaignRecipientPersistenceQueue queue,
        IServiceScopeFactory scopeFactory,
        IConnectionMultiplexer redis,
        ILogger<CampaignRecipientPersistenceWorker> logger,
        Func<AnalyticsDbContext, CancellationToken, Task<(DbConnection Connection, Func<Task> CloseAsync)>> openConnectionAsync,
        Func<DbConnection, IEnumerable<RecipientStageRow>, CancellationToken, Task> copyToStageAsync)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _redisDb = redis.GetDatabase();
        _logger = logger;
        _openConnectionAsync = openConnectionAsync;
        _copyToStageAsync = copyToStageAsync;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var campaignEvent in _queue.DequeueAllAsync(stoppingToken))
        {
            await ProcessItemAsync(campaignEvent, stoppingToken);
        }
    }

    internal async Task ProcessItemAsync(CampaignStartedDomainEvent request, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();

            var snapshot = await db.CampaignSnapshots
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    s => s.CampaignId == request.Id && s.TenantId == request.TenantId,
                    stoppingToken);

            if (snapshot is null)
            {
                _logger.LogWarning(
                    "CampaignSnapshot not found for recipient persistence. CampaignId={CampaignId}",
                    request.Id);
                return;
            }

            if (snapshot.RecipientsPersisted)
            {
                _logger.LogInformation(
                    "Recipients already persisted for CampaignId={CampaignId}. Skipping.",
                    request.Id);
                return;
            }

            var recipientCount = await PersistRecipientsIdempotentlyAsync(
                db, request, snapshot.CreatedAt, stoppingToken);

            _logger.LogInformation(
                "Persisted {RecipientCount} recipients for CampaignId: {CampaignId}",
                recipientCount, request.Id);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Background recipient persistence failed for CampaignId={CampaignId}",
                request.Id);
        }
        finally
        {
            _queue.MarkCompleted(request.TenantId, request.Id);
        }
    }

    internal static ContactSearchDocument? TryParseContact(RedisValue value)
    {
        var rawContact = value.ToString();
        if (string.IsNullOrWhiteSpace(rawContact))
        {
            return null;
        }

        var contact = JsonSerializer.Deserialize<ContactSearchDocument>(rawContact, JsonOptions);
        return contact is { Id: var id } && id != Guid.Empty ? contact : null;
    }

    private async Task<int> PersistRecipientsIdempotentlyAsync(
        AnalyticsDbContext db,
        CampaignStartedDomainEvent request,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken)
    {
        var (connection, closeAsync) = await _openConnectionAsync(db, cancellationToken);

        try
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

            await ExecuteNonQueryAsync(connection, transaction, CreateTempStageTableSql, cancellationToken);
            await _copyToStageAsync(connection, ReadRecipientStageRows(request, createdAt), cancellationToken);
            await ExecuteNonQueryAsync(connection, transaction, MergeStageRecipientsSql, cancellationToken);

            var totalCount = await CountRecipientsAsync(
                connection, transaction, request.Id, request.TenantId, cancellationToken);

            await UpdateSnapshotAsync(
                connection, transaction, request.Id, request.TenantId, totalCount, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return totalCount;
        }
        finally
        {
            await closeAsync();
        }
    }

    private IEnumerable<RecipientStageRow> ReadRecipientStageRows(
        CampaignStartedDomainEvent request,
        DateTimeOffset createdAt)
    {
        foreach (var entry in _redisDb.HashScan(request.CacheContactsKey, pageSize: 500))
        {
            var contact = TryParseContact(entry.Value);
            if (contact is null)
            {
                continue;
            }

            yield return new RecipientStageRow(
                Guid.CreateVersion7(),
                request.Id,
                request.TenantId,
                contact.Id,
                JsonSerializer.Serialize(contact, JsonOptions),
                createdAt);
        }
    }

    private static async Task<(DbConnection Connection, Func<Task> CloseAsync)> OpenDbConnectionAsync(
        AnalyticsDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        return (db.Database.GetDbConnection(), () => db.Database.CloseConnectionAsync());
    }

    private static async Task CopyContactsWithNpgsqlAsync(
        DbConnection connection,
        IEnumerable<RecipientStageRow> rows,
        CancellationToken cancellationToken)
    {
        var npgsqlConnection = (NpgsqlConnection)connection;
        await using var importer = await npgsqlConnection.BeginBinaryImportAsync(CopyToStageCommand, cancellationToken);

        foreach (var row in rows)
        {
            await importer.StartRowAsync(cancellationToken);
            await importer.WriteAsync(row.Id, cancellationToken);
            await importer.WriteAsync(row.CampaignId, cancellationToken);
            await importer.WriteAsync(row.TenantId, cancellationToken);
            await importer.WriteAsync(row.ContactId, cancellationToken);
            await importer.WriteAsync(row.ContactJson, NpgsqlDbType.Jsonb, cancellationToken);
            await importer.WriteAsync(row.CreatedAt, NpgsqlDbType.TimestampTz, cancellationToken);
        }

        await importer.CompleteAsync(cancellationToken);
    }

    private static async Task ExecuteNonQueryAsync(
        DbConnection connection,
        DbTransaction transaction,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<int> CountRecipientsAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid campaignId,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = CountCampaignRecipientsSql;
        AddParameter(command, "campaignId", campaignId);
        AddParameter(command, "tenantId", tenantId);

        var scalar = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(scalar, CultureInfo.InvariantCulture);
    }

    private static async Task UpdateSnapshotAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid campaignId,
        Guid tenantId,
        int recipientCount,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = MarkRecipientsPersistedSql;
        AddParameter(command, "recipientCount", recipientCount);
        AddParameter(command, "campaignId", campaignId);
        AddParameter(command, "tenantId", tenantId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    internal sealed record RecipientStageRow(
        Guid Id,
        Guid CampaignId,
        Guid TenantId,
        Guid ContactId,
        string ContactJson,
        DateTimeOffset CreatedAt);
}
