namespace InboxHero.Shared.Ef;

public static class CosmosQueryExtensions
{
    public static IQueryable<TEntity> WithTenantPartitionKey<TEntity>(
        this IQueryable<TEntity> query,
        DbContext dbContext,
        Guid tenantId)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(dbContext);

        return dbContext.Database.IsCosmos()
            ? query.WithPartitionKey(tenantId)
            : query;
    }
}
