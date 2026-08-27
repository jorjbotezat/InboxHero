namespace InboxHero.TenantManagementService.Infrastructure;

public sealed class SqlKeycloakShadowUserProvisioningLock(TenantManagementDbContext db)
    : IKeycloakShadowUserProvisioningLock
{
    public async Task<IAsyncDisposable> AcquireAsync(string realm, string normalizedEmail, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(realm);
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedEmail);
        var resource = ResourceName(realm, normalizedEmail);
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = """
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive',
                    @LockOwner = 'Session', @LockTimeout = 30000;
                SELECT @result;
                """;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@resource";
            parameter.Value = resource;
            command.Parameters.Add(parameter);
            if (Convert.ToInt32(await command.ExecuteScalarAsync(ct)) < 0)
            {
                throw new TimeoutException("Could not acquire the Keycloak shadow-user provisioning lock.");
            }

            return new Releaser(db, resource);
        }
        catch
        {
            await db.Database.CloseConnectionAsync();
            throw;
        }
    }

    public static string ResourceName(string realm, string normalizedEmail) =>
        $"InboxHero:KeycloakShadowUser:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{realm}\0{normalizedEmail}")))}";

    private sealed class Releaser(TenantManagementDbContext db, string resource) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var command = db.Database.GetDbConnection().CreateCommand();
                command.CommandText = "EXEC sp_releaseapplock @Resource = @resource, @LockOwner = 'Session';";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@resource";
                parameter.Value = resource;
                command.Parameters.Add(parameter);
                await command.ExecuteNonQueryAsync();
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
