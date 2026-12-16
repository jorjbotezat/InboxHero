namespace InboxHero.SegmentationService.Infrastructure.DbContexts;

public sealed class SegmentationServiceDbContext(DbContextOptions<SegmentationServiceDbContext> options) : DbContext(options)
{
    public DbSet<Segment> Segments => Set<Segment>();

    public IQueryable<Segment> SegmentsForTenant(Guid tenantId) =>
        Segments.WithTenantPartitionKey(this, tenantId).Where(s => s.TenantId == tenantId);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultContainer(ResourceNames.CosmosContainer.Segments);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SegmentationServiceDbContext).Assembly);

        modelBuilder.ApplyConfiguration(new OutboxMessageEntityCosmosDbTypeConfiguration());

        base.OnModelCreating(modelBuilder);
    }
}
