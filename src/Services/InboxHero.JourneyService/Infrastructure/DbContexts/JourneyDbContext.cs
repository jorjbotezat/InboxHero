namespace InboxHero.JourneyService.Infrastructure.DbContexts;

public sealed class JourneyDbContext(DbContextOptions<JourneyDbContext> options) : DbContext(options), IOutboxDbContext
{
    public DbSet<Journey> Journeys => Set<Journey>();
    public DbSet<JourneyVersion> JourneyVersions => Set<JourneyVersion>();
    public DbSet<JourneyEnrollment> JourneyEnrollments => Set<JourneyEnrollment>();
    public DbSet<JourneyStepExecution> JourneyStepExecutions => Set<JourneyStepExecution>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(JourneyDbContext).Assembly);
    }
}
