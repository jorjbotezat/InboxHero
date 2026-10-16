using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InboxHero.TenantManagementService.Infrastructure.DbContexts;

public sealed class TenantManagementDbContextFactory : IDesignTimeDbContextFactory<TenantManagementDbContext>
{
    public TenantManagementDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<TenantManagementDbContext>();
        optionsBuilder.UseSqlServer("Server=localhost;Database=TenantManagementDb;Integrated Security=True;TrustServerCertificate=True");

        return new TenantManagementDbContext(optionsBuilder.Options);
    }
}
