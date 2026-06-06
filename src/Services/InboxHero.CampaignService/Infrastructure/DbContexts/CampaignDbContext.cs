namespace InboxHero.CampaignService.Infrastructure.DbContexts;

public sealed class CampaignDbContext(DbContextOptions<CampaignDbContext> options) : DbContext(options), IOutboxDbContext
{
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<AutomationJourney> AutomationJourneys => Set<AutomationJourney>();
    public DbSet<JourneyInstance> JourneyInstances => Set<JourneyInstance>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CampaignDbContext).Assembly);
    }
}
