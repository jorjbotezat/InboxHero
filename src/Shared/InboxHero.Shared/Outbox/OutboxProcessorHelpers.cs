using System.Diagnostics;
using System.Text.Json;

using Confluent.Kafka;

using InboxHero.Shared.Contracts.Messaging;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InboxHero.Shared.Outbox;

internal static class OutboxProcessorHelpers
{
    public static async Task<int> ProcessBatchAsync<TContext>(
        IServiceProvider serviceProvider,
        Func<TContext, CancellationToken, Task<List<OutboxMessage>>> fetchBatchAsync,
        Func<IReadOnlyList<OutboxMessage>, CancellationToken, Task<HashSet<string>>> publishBatchAsync,
        CancellationToken ct)
        where TContext : DbContext, IOutboxDbContext
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TContext>();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        var messages = await fetchBatchAsync(dbContext, ct);
        if (messages.Count == 0)
        {
            await transaction.CommitAsync(ct);
            return 0;
        }

        var failed = await publishBatchAsync(messages, ct);
        return await CompleteBatchAsync(dbContext, transaction, messages, failed, ct);
    }

    public static Message<string, string> BuildKafkaMessage(OutboxMessage message)
    {
        var envelope = new OutboxEnvelope
        {
            Id = message.Id,
            Type = message.Type,
            Payload = message.Payload,
            TenantId = message.TenantId,
            OccurredOn = message.OccurredOn,
            CorrelationId = Activity.Current?.Id
        };

        return new Message<string, string>
        {
            Key = $"{message.TenantId}:{message.Id}",
            Value = JsonSerializer.Serialize(envelope)
        };
    }

    public static void RecordFailure(OutboxMessage message, string errorReason, HashSet<string> failed)
    {
        failed.Add(message.Id);
        message.Error = errorReason;
        message.RetryCount++;
    }

    private static async Task<int> CompleteBatchAsync<TContext>(
        TContext dbContext,
        IDbContextTransaction transaction,
        IReadOnlyList<OutboxMessage> messages,
        HashSet<string> failed,
        CancellationToken ct)
        where TContext : DbContext, IOutboxDbContext
    {
        var now = DateTime.UtcNow;
        foreach (var message in messages)
        {
            if (failed.Contains(message.Id))
            {
                continue;
            }

            message.Processed = true;
            message.ProcessedOn = now;
            message.Error = null;
        }

        await dbContext.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return messages.Count - failed.Count;
    }
}
