using Azure;
using Azure.Data.Tables;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public static class AzureTableBatchHelper
{
    public const int MaxBatchSize = 100;

    public static async Task SubmitUpsertBatchAsync<T>(
        TableClient tableClient,
        IEnumerable<T> entities,
        TableTransactionActionType actionType = TableTransactionActionType.UpsertReplace,
        CancellationToken cancellationToken = default)
        where T : class, ITableEntity
    {
        ArgumentNullException.ThrowIfNull(tableClient);
        ArgumentNullException.ThrowIfNull(entities);

        var batch = new List<TableTransactionAction>(MaxBatchSize);
        string? currentPartitionKey = null;

        foreach (var entity in entities)
        {
            if (currentPartitionKey is not null &&
                (!string.Equals(currentPartitionKey, entity.PartitionKey, StringComparison.Ordinal) || batch.Count >= MaxBatchSize))
            {
                await tableClient.SubmitTransactionAsync(batch, cancellationToken);
                batch.Clear();
            }

            currentPartitionKey = entity.PartitionKey;
            batch.Add(new TableTransactionAction(actionType, entity));
        }

        if (batch.Count > 0)
        {
            await tableClient.SubmitTransactionAsync(batch, cancellationToken);
        }
    }

    public static async Task SubmitDeleteBatchAsync(
        TableClient tableClient,
        IEnumerable<(string PartitionKey, string RowKey, ETag ETag)> keys,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tableClient);
        ArgumentNullException.ThrowIfNull(keys);

        var batch = new List<TableTransactionAction>(MaxBatchSize);
        string? currentPartitionKey = null;

        foreach (var (partitionKey, rowKey, etag) in keys)
        {
            if (currentPartitionKey is not null &&
                (!string.Equals(currentPartitionKey, partitionKey, StringComparison.Ordinal) || batch.Count >= MaxBatchSize))
            {
                await tableClient.SubmitTransactionAsync(batch, cancellationToken);
                batch.Clear();
            }

            currentPartitionKey = partitionKey;
            var stub = new TableEntity(partitionKey, rowKey)
            {
                ETag = etag == default ? ETag.All : etag
            };
            batch.Add(new TableTransactionAction(TableTransactionActionType.Delete, stub));
        }

        if (batch.Count > 0)
        {
            await tableClient.SubmitTransactionAsync(batch, cancellationToken);
        }
    }
}
