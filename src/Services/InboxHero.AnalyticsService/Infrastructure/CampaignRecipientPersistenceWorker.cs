namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class CampaignRecipientPersistenceWorker(
    ICampaignRecipientPersistenceQueue queue,
    IServiceScopeFactory scopeFactory,
    IConnectionMultiplexer redis,
    ILogger<CampaignRecipientPersistenceWorker> logger) : BackgroundService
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

    private readonly IDatabase _redisDb = redis.GetDatabase();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var campaignEvent in queue.DequeueAllAsync(stoppingToken))
        {
            await ProcessItemAsync(campaignEvent, stoppingToken);
        }
    }

    internal async Task ProcessItemAsync(CampaignStartedDomainEvent request, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();

            var snapshot = await db.CampaignSnapshots
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    s => s.CampaignId == request.Id && s.TenantId == request.TenantId,
                    stoppingToken);

            if (snapshot is null)
            {
                logger.LogWarning(
                    "CampaignSnapshot not found for recipient persistence. CampaignId={CampaignId}",
                    request.Id);
                return;
            }

            if (snapshot.RecipientsPersisted)
            {
                logger.LogInformation(
                    "Recipients already persisted for CampaignId={CampaignId}. Skipping.",
                    request.Id);
                return;
            }

            var recipientCount = await PersistRecipientsIdempotentlyAsync(
                db, request, snapshot.CreatedAt, stoppingToken);

            logger.LogInformation(
                "Persisted {RecipientCount} recipients for CampaignId: {CampaignId}",
                recipientCount, request.Id);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Background recipient persistence failed for CampaignId={CampaignId}",
                request.Id);
        }
        finally
        {
            queue.MarkCompleted(request.TenantId, request.Id);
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
        await db.Database.OpenConnectionAsync(cancellationToken);

        try
        {
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

            await ExecuteNonQueryAsync(connection, transaction, CreateTempStageTableSql, cancellationToken);
            await CopyContactsToStageAsync(connection, request, createdAt, cancellationToken);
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
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task CopyContactsToStageAsync(
        NpgsqlConnection connection,
        CampaignStartedDomainEvent request,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken)
    {
        await using var importer = await connection.BeginBinaryImportAsync(CopyToStageCommand, cancellationToken);

        foreach (var entry in _redisDb.HashScan(request.CacheContactsKey, pageSize: 500))
        {
            var contact = TryParseContact(entry.Value);
            if (contact is null)
            {
                continue;
            }

            await importer.StartRowAsync(cancellationToken);
            await importer.WriteAsync(Guid.CreateVersion7(), cancellationToken);
            await importer.WriteAsync(request.Id, cancellationToken);
            await importer.WriteAsync(request.TenantId, cancellationToken);
            await importer.WriteAsync(contact.Id, cancellationToken);
            await importer.WriteAsync(JsonSerializer.Serialize(contact, JsonOptions), NpgsqlDbType.Jsonb, cancellationToken);
            await importer.WriteAsync(createdAt, NpgsqlDbType.TimestampTz, cancellationToken);
        }

        await importer.CompleteAsync(cancellationToken);
    }

    private static async Task ExecuteNonQueryAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<int> CountRecipientsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid campaignId,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(CountCampaignRecipientsSql, connection, transaction);
        command.Parameters.AddWithValue("campaignId", campaignId);
        command.Parameters.AddWithValue("tenantId", tenantId);

        var scalar = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(scalar, CultureInfo.InvariantCulture);
    }

    private static async Task UpdateSnapshotAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid campaignId,
        Guid tenantId,
        int recipientCount,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(MarkRecipientsPersistedSql, connection, transaction);
        command.Parameters.AddWithValue("recipientCount", recipientCount);
        command.Parameters.AddWithValue("campaignId", campaignId);
        command.Parameters.AddWithValue("tenantId", tenantId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
