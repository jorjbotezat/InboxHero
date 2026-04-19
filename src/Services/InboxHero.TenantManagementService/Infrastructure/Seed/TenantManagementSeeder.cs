namespace InboxHero.TenantManagementService.Infrastructure.Seed;

public static class TenantManagementSeeder
{
    public static async Task SeedAsync(IServiceProvider services, IHostEnvironment env)
    {
        if (!env.IsDevelopment())
            return;

        using var scope = services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TenantManagementDbContext>();
        var loggerFactory = scope.ServiceProvider.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger(nameof(TenantManagementSeeder));

        logger.LogInformation("Ensuring SQL Server database and running migrations...");
        try
        {
            await dbContext.Database.MigrateAsync();
            logger.LogInformation("SQL Server database migrations completed successfully.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error running database migrations.");
            throw;
        }

        // Development-only seed: insert the default Tenant and TenantMembership if they don't already exist
        var seedId = new Guid("a0000000-0000-0000-0000-000000000001");
        var seedTenantId = new Guid("08fa3a83-ceec-411c-90f8-fff7b98f27af");
        const string seedUserId = "22efff06-41c5-4e7a-9351-cfa56595eb51";

        // 1. Seed the Tenant record
        var tenantExists = await dbContext.Tenants.AnyAsync(t => t.Id == seedTenantId);
        if (!tenantExists)
        {
            var seedTenant = Tenant.Create(seedTenantId, "Demo Tenant");
            dbContext.Tenants.Add(seedTenant);
            await dbContext.SaveChangesAsync();
            logger.LogInformation("Dev seed: inserted Tenant 'Demo Tenant' ({TenantId}).", seedTenantId);
        }
        else
        {
            logger.LogInformation("Dev seed: Tenant already exists, skipping.");
        }

        // 2. Seed the TenantMembership record
        var alreadySeeded = await dbContext.TenantMemberships.AnyAsync(m =>
            m.Id == seedId || (m.TenantId == seedTenantId && m.UserId == seedUserId));

        if (!alreadySeeded)
        {
            var seedMembership = TenantMembership.CreateWithId(
                id: seedId,
                tenantId: seedTenantId,
                userId: seedUserId,
                userEmail: "owner@inboxhero.local",
                roles: ["TenantOwner"]);
            dbContext.TenantMemberships.Add(seedMembership);
            await dbContext.SaveChangesAsync();
            logger.LogInformation("Dev seed: inserted default TenantMembership for {Email}.", seedMembership.UserEmail);
        }
        else
        {
            logger.LogInformation("Dev seed: TenantMembership already exists, skipping.");
        }
    }
}
