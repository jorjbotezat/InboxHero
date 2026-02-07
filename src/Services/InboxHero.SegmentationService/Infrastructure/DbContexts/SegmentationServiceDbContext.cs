using InboxHero.Shared.Aspire;

namespace InboxHero.SegmentationService.Infrastructure.DbContexts;

public sealed class SegmentationServiceDbContext(DbContextOptions<SegmentationServiceDbContext> options) : DbContext(options)
{
    public DbSet<Segment> Segments => Set<Segment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultContainer(ResourceNames.CosmosContainer.Segments);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SegmentationServiceDbContext).Assembly);

        modelBuilder.ApplyConfiguration(new OutboxMessageEntityCosmosDbTypeConfiguration());

        base.OnModelCreating(modelBuilder);
    }
}
