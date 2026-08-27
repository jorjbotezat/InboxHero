namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>
/// Uses SQL Server application locks, so concurrent service instances preserve per-membership ordering
/// and serialize changes to the same tenant aggregate.
/// </summary>
public sealed class SqlTenantMembershipOperationLock(
    TenantManagementDbContext db,
    ILogger<SqlTenantMembershipOperationLock> logger) : ITenantMembershipOperationLock
{
    public async Task<IAsyncDisposable> AcquireAsync(Guid tenantId, string userId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var membershipResource = ResourceName(tenantId, userId);
        var tenantResource = TenantResourceName(tenantId);
        await db.Database.OpenConnectionAsync(ct);

        var acquiredResources = new List<string>(capacity: 2);
        try
        {
            // All paths take locks in this order. This preserves the existing ordering for one
            // user while preventing distinct-user operations from using stale Tenant aggregates.
            await AcquireResourceAsync(membershipResource, ct);
            acquiredResources.Add(membershipResource);

            await AcquireResourceAsync(tenantResource, ct);
            acquiredResources.Add(tenantResource);

            logger.LogDebug(
                "Acquired SQL membership and tenant aggregate operation locks for tenant {TenantId}, user {UserId}.",
                tenantId,
                userId);
            return new Releaser(db, acquiredResources, logger);
        }
        catch
        {
            await ReleaseResourcesAsync(acquiredResources);
            await db.Database.CloseConnectionAsync();
            throw;
        }
    }

    public static string ResourceName(Guid tenantId, string userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return $"InboxHero:TenantMembership:{tenantId:D}:{userId}";
    }

    public static string TenantResourceName(Guid tenantId) =>
        $"InboxHero:TenantAggregate:{tenantId:D}";

    private async Task AcquireResourceAsync(string resource, CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = @resource,
                @LockMode = 'Exclusive',
                @LockOwner = 'Session',
                @LockTimeout = 30000;
            SELECT @result;
            """;
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@resource";
        parameter.Value = resource;
        command.Parameters.Add(parameter);

        var result = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
        if (result < 0)
        {
            throw new TimeoutException(
                $"Could not acquire the tenant membership operation lock '{resource}'. SQL Server result: {result}.");
        }
    }

    private async Task ReleaseResourcesAsync(IEnumerable<string> resources)
    {
        foreach (var resource in resources.Reverse())
        {
            try
            {
                await ReleaseResourceAsync(db, resource);
            }
            catch (Exception releaseException)
            {
                logger.LogError(releaseException, "Failed to release SQL operation lock {Resource}.", resource);
            }
        }
    }

    private static async Task ReleaseResourceAsync(TenantManagementDbContext db, string resource)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "EXEC sp_releaseapplock @Resource = @resource, @LockOwner = 'Session';";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@resource";
        parameter.Value = resource;
        command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class Releaser(
        TenantManagementDbContext db,
        IReadOnlyList<string> resources,
        ILogger logger) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                foreach (var resource in resources.Reverse())
                {
                    await ReleaseResourceAsync(db, resource);
                    logger.LogDebug("Released SQL operation lock {Resource}.", resource);
                }
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
