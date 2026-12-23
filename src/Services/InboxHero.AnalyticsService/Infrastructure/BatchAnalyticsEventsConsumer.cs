namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class BatchAnalyticsEventsConsumer(
    string bootstrapServers,
    string groupId,
    string topicName,
    IServiceScopeFactory scopeFactory,
    ILogger<BatchAnalyticsEventsConsumer> logger,
    IProducer<string, string>? dlqProducer = null,
    IConsumer<string, string>? consumer = null,
    ICampaignMetricsBroadcaster? broadcaster = null,
    ICampaignExecutiveSummaryQueue? summaryQueue = null)
    : BatchKafkaConsumerBase(bootstrapServers, groupId, topicName, logger, dlqProducer, consumer)
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly ICampaignMetricsBroadcaster? _broadcaster = broadcaster;
    private readonly ICampaignExecutiveSummaryQueue? _summaryQueue = summaryQueue;

    public override async Task ProcessBatchAsync(
        IConsumer<string, string> consumer,
        List<ConsumeResult<string, string>> batch,
        CancellationToken ct)
    {
        var rows = new Dictionary<string, AnalyticsRow>();
        var completedCampaigns = new HashSet<(Guid TenantId, Guid CampaignId)>();

        foreach (var cr in batch)
        {
            var row = TryExtractRow(cr, completedCampaigns);
            if (row is not null)
            {
                rows[row.Id] = row; // Deduplicate by Id within batch
            }
        }

        if (rows.Count > 0)
        {
            await ExecuteBatchInsertWithRetryAsync(rows.Values, batch, ct);
        }

        CommitBatchOffsets(consumer, batch);
        NotifyPostBatchSubscribers(rows.Values, completedCampaigns);
    }

    private void NotifyPostBatchSubscribers(
        IEnumerable<AnalyticsRow> rows,
        HashSet<(Guid TenantId, Guid CampaignId)> completedCampaigns)
    {
        if (_broadcaster is not null)
        {
            var updatedCampaigns = rows
                .Select(r => (r.TenantId, r.CampaignId))
                .Distinct();

            foreach (var (tenantId, campaignId) in updatedCampaigns)
            {
                var isCompleted = completedCampaigns.Contains((tenantId, campaignId));
                _broadcaster.MarkDirty(tenantId, campaignId, isCompleted);
            }

            foreach (var (tenantId, campaignId) in completedCampaigns)
            {
                _broadcaster.MarkDirty(tenantId, campaignId, isCompleted: true);
            }
        }

        if (_summaryQueue is not null)
        {
            foreach (var (tenantId, campaignId) in completedCampaigns)
            {
                _summaryQueue.TryEnqueue(tenantId, campaignId);
            }
        }
    }

    private AnalyticsRow? TryExtractRow(
        ConsumeResult<string, string> cr,
        HashSet<(Guid TenantId, Guid CampaignId)>? completedCampaigns = null)
    {
        var raw = cr.Message?.Value;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            var envelope = JsonSerializer.Deserialize(raw, SharedContractsJsonContext.Default.OutboxEnvelope);
            if (envelope is null || string.IsNullOrWhiteSpace(envelope.Type) || string.IsNullOrWhiteSpace(envelope.Payload))
            {
                return null;
            }

            return MapEnvelopeToRow(envelope, completedCampaigns);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to deserialize event at partition {Partition} offset {Offset}", cr.Partition, cr.Offset);
            return null;
        }
    }

    private AnalyticsRow? MapEnvelopeToRow(
        OutboxEnvelope envelope,
        HashSet<(Guid TenantId, Guid CampaignId)>? completedCampaigns)
    {
        switch (envelope.Type)
        {
            case nameof(EmailSentEvent):
                return DeserializeSentRow(envelope.Payload);

            case nameof(EmailFailedEvent):
                return DeserializeFailedRow(envelope.Payload);

            case nameof(AnalyticsEventIngested):
                return DeserializeIngestedRow(envelope.Payload);

            case nameof(CampaignEmailsCompletedEvent):
                RecordCompletedCampaign(envelope.Payload, completedCampaigns);
                return null;

            default:
                Logger.LogDebug("Ignoring event type {Type} in topic {Topic}", envelope.Type, TopicName);
                return null;
        }
    }

    private static AnalyticsRow? DeserializeSentRow(string payload)
    {
        var sent = JsonSerializer.Deserialize<EmailSentEvent>(payload, JsonSerializerOptions.Web);
        if (sent is null)
        {
            return null;
        }

        var id = sent.JourneyEnrollmentId is Guid enrollmentId
            ? $"{sent.CampaignId}-{sent.ContactId}-{enrollmentId:N}-EmailSent"
            : $"{sent.CampaignId}-{sent.ContactId}-EmailSent";

        return new AnalyticsRow(
            id,
            "EmailSent",
            sent.CampaignId,
            sent.ContactId,
            sent.TenantId,
            new DateTimeOffset(sent.SentAt, TimeSpan.Zero),
            null, null, null, null,
            sent.JourneyEnrollmentId.HasValue);
    }

    private static AnalyticsRow? DeserializeFailedRow(string payload)
    {
        var failed = JsonSerializer.Deserialize<EmailFailedEvent>(payload, JsonSerializerOptions.Web);
        if (failed is null)
        {
            return null;
        }

        var id = failed.JourneyEnrollmentId is Guid enrollmentId
            ? $"{failed.CampaignId}-{failed.ContactId}-{enrollmentId:N}-EmailFailed"
            : $"{failed.CampaignId}-{failed.ContactId}-EmailFailed";

        return new AnalyticsRow(
            id,
            "EmailFailed",
            failed.CampaignId,
            failed.ContactId,
            failed.TenantId,
            new DateTimeOffset(failed.FailedAt, TimeSpan.Zero),
            null, null, null, null,
            false);
    }

    private static AnalyticsRow? DeserializeIngestedRow(string payload)
    {
        var ingested = JsonSerializer.Deserialize(payload, SharedContractsJsonContext.Default.AnalyticsEventIngested);
        return ingested is null || string.IsNullOrWhiteSpace(ingested.Id)
            ? null
            : new AnalyticsRow(
                ingested.Id,
                ingested.EventType.ToString(),
                ingested.CampaignId,
                ingested.ContactId,
                ingested.TenantId,
                ingested.Timestamp,
                ingested.LinkId,
                ingested.Url,
                ingested.UserAgent,
                ingested.IpHash,
                false);
    }

    private static void RecordCompletedCampaign(
        string payload,
        HashSet<(Guid TenantId, Guid CampaignId)>? completedCampaigns)
    {
        var completed = JsonSerializer.Deserialize<CampaignEmailsCompletedEvent>(payload, JsonSerializerOptions.Web);
        if (completed is not null && completedCampaigns is not null)
        {
            completedCampaigns.Add((completed.TenantId, completed.CampaignId));
        }
    }

    private async Task ExecuteBatchInsertWithRetryAsync(
        IReadOnlyCollection<AnalyticsRow> rows,
        List<ConsumeResult<string, string>> batch,
        CancellationToken ct)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();
                await InsertRowsAsync(dbContext, rows, ct);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                Logger.LogWarning(ex, "Batch insert attempt {Attempt}/{Max} failed for topic {Topic}. Retrying...",
                    attempt, maxAttempts, TopicName);
                await Task.Delay(Random.Shared.Next(200, 500), ct);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Batch insert failed after {Max} attempts for topic {Topic}. Falling back to single-row processing.",
                    maxAttempts, TopicName);
                await ProcessRowsIndividuallyFallbackAsync(batch, ct);
                return;
            }
        }
    }

    private async Task ProcessRowsIndividuallyFallbackAsync(
        List<ConsumeResult<string, string>> batch,
        CancellationToken ct)
    {
        foreach (var cr in batch)
        {
            try
            {
                var row = TryExtractRow(cr);
                if (row is not null)
                {
                    await using var scope = _scopeFactory.CreateAsyncScope();
                    var dbContext = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();
                    await InsertRowsAsync(dbContext, [row], ct);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Single-row fallback failed for message Partition={Partition} Offset={Offset}. Sending to DLQ.",
                    cr.Partition, cr.Offset);
                await PublishToDlqAsync(cr, ex);
            }
        }
    }

    private static async Task InsertRowsAsync(
        AnalyticsDbContext dbContext,
        IReadOnlyCollection<AnalyticsRow> rows,
        CancellationToken ct)
    {
        if (rows.Count == 0)
        {
            return;
        }

        if (!dbContext.Database.IsRelational())
        {
            await InsertRowsInMemoryAsync(dbContext, rows, ct);
            return;
        }

        await InsertRowsRelationalAsync(dbContext, rows, ct);
    }

    private static async Task InsertRowsInMemoryAsync(
        AnalyticsDbContext dbContext,
        IReadOnlyCollection<AnalyticsRow> rows,
        CancellationToken ct)
    {
        foreach (var row in rows)
        {
            if (await dbContext.AnalyticsEvents.AnyAsync(e => e.Id == row.Id, ct))
            {
                continue;
            }

            dbContext.AnalyticsEvents.Add(new AnalyticsEvent
            {
                Id = row.Id,
                EventType = Enum.Parse<AnalyticsEventType>(row.EventType),
                CampaignId = row.CampaignId,
                ContactId = row.ContactId,
                TenantId = row.TenantId,
                Timestamp = row.Timestamp,
                LinkId = row.LinkId,
                Url = row.Url,
                UserAgent = row.UserAgent,
                IpHash = row.IpHash
            });
        }

        await dbContext.SaveChangesAsync(ct);

        await UpsertJourneyRecipientsInMemoryAsync(dbContext, rows, ct);
    }

    private static async Task UpsertJourneyRecipientsInMemoryAsync(
        AnalyticsDbContext dbContext,
        IReadOnlyCollection<AnalyticsRow> rows,
        CancellationToken ct)
    {
        var journeyRows = rows.Where(r => r.UpsertJourneyRecipient).DistinctBy(r => (r.CampaignId, r.ContactId)).ToList();
        if (journeyRows.Count == 0)
        {
            return;
        }

        foreach (var row in journeyRows)
        {
            if (await dbContext.CampaignRecipients.AnyAsync(
                    r => r.CampaignId == row.CampaignId && r.ContactId == row.ContactId, ct))
            {
                continue;
            }

            dbContext.CampaignRecipients.Add(new CampaignRecipient
            {
                Id = Guid.CreateVersion7(),
                CampaignId = row.CampaignId,
                TenantId = row.TenantId,
                ContactId = row.ContactId,
                ContactContent = "{}",
                CreatedAt = row.Timestamp
            });
        }

        await dbContext.SaveChangesAsync(ct);
    }

    private static async Task InsertRowsRelationalAsync(
        AnalyticsDbContext dbContext,
        IReadOnlyCollection<AnalyticsRow> rows,
        CancellationToken ct)
    {
        await dbContext.Database.OpenConnectionAsync(ct);
        try
        {
            var conn = dbContext.Database.GetDbConnection();
            await using var cmd = BuildBatchInsertCommand(conn, rows);
            await cmd.ExecuteNonQueryAsync(ct);

            var journeyRows = rows.Where(r => r.UpsertJourneyRecipient).DistinctBy(r => (r.CampaignId, r.ContactId)).ToList();
            if (journeyRows.Count > 0)
            {
                await using var recipientCmd = BuildJourneyRecipientsUpsertCommand(conn, journeyRows);
                await recipientCmd.ExecuteNonQueryAsync(ct);
            }
        }
        finally
        {
            await dbContext.Database.CloseConnectionAsync();
        }
    }

    private static DbCommand BuildJourneyRecipientsUpsertCommand(
        DbConnection conn,
        List<AnalyticsRow> journeyRows)
    {
        var cmd = conn.CreateCommand();
        var sb = new StringBuilder();
        sb.Append("""
            INSERT INTO "CampaignRecipients"
                ("Id", "CampaignId", "TenantId", "ContactId", "ContactContent", "CreatedAt")
            VALUES 
            """);

        var paramIndex = 0;
        var firstRow = true;
        foreach (var row in journeyRows)
        {
            if (!firstRow)
            {
                sb.Append(", ");
            }

            firstRow = false;
            sb.Append($"(@r{paramIndex}, @r{paramIndex + 1}, @r{paramIndex + 2}, @r{paramIndex + 3}, @r{paramIndex + 4}, @r{paramIndex + 5})");
            AddParam(cmd, $"@r{paramIndex}", Guid.CreateVersion7());
            AddParam(cmd, $"@r{paramIndex + 1}", row.CampaignId);
            AddParam(cmd, $"@r{paramIndex + 2}", row.TenantId);
            AddParam(cmd, $"@r{paramIndex + 3}", row.ContactId);
            AddParam(cmd, $"@r{paramIndex + 4}", "{}");
            AddParam(cmd, $"@r{paramIndex + 5}", row.Timestamp);
            paramIndex += 6;
        }

        sb.Append(" ON CONFLICT (\"CampaignId\", \"ContactId\") DO NOTHING;");
        cmd.CommandText = sb.ToString();
        return cmd;
    }

    private static DbCommand BuildBatchInsertCommand(DbConnection conn, IReadOnlyCollection<AnalyticsRow> rows)
    {
        var cmd = conn.CreateCommand();
        var sb = new StringBuilder();
        sb.Append("""
            INSERT INTO "AnalyticsEvents"
                ("Id", "EventType", "CampaignId", "ContactId", "TenantId", "Timestamp", "LinkId", "Url", "UserAgent", "IpHash")
            VALUES 
            """);

        var paramIndex = 0;
        var firstRow = true;
        foreach (var row in rows)
        {
            if (!firstRow)
            {
                sb.Append(", ");
            }

            firstRow = false;
            AppendRowParameters(cmd, sb, row, paramIndex);
            paramIndex += 10;
        }

        sb.Append(" ON CONFLICT (\"Id\") DO NOTHING;");
        cmd.CommandText = sb.ToString();
        return cmd;
    }

    private static void AppendRowParameters(DbCommand cmd, StringBuilder sb, AnalyticsRow row, int paramIndex)
    {
        sb.Append($"(@p{paramIndex}, @p{paramIndex + 1}, @p{paramIndex + 2}, @p{paramIndex + 3}, @p{paramIndex + 4}, @p{paramIndex + 5}, @p{paramIndex + 6}, @p{paramIndex + 7}, @p{paramIndex + 8}, @p{paramIndex + 9})");

        AddParam(cmd, $"@p{paramIndex}", row.Id);
        AddParam(cmd, $"@p{paramIndex + 1}", row.EventType);
        AddParam(cmd, $"@p{paramIndex + 2}", row.CampaignId);
        AddParam(cmd, $"@p{paramIndex + 3}", row.ContactId);
        AddParam(cmd, $"@p{paramIndex + 4}", row.TenantId);
        AddParam(cmd, $"@p{paramIndex + 5}", row.Timestamp);
        AddParam(cmd, $"@p{paramIndex + 6}", (object?)row.LinkId ?? DBNull.Value);
        AddParam(cmd, $"@p{paramIndex + 7}", (object?)row.Url ?? DBNull.Value);
        AddParam(cmd, $"@p{paramIndex + 8}", (object?)row.UserAgent ?? DBNull.Value);
        AddParam(cmd, $"@p{paramIndex + 9}", (object?)row.IpHash ?? DBNull.Value);
    }

    private static void AddParam(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    private sealed record AnalyticsRow(
        string Id,
        string EventType,
        Guid CampaignId,
        Guid ContactId,
        Guid TenantId,
        DateTimeOffset Timestamp,
        Guid? LinkId,
        string? Url,
        string? UserAgent,
        string? IpHash,
        bool UpsertJourneyRecipient);
}
