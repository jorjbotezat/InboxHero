namespace InboxHero.AnalyticsService.Infrastructure.DbContexts;

public sealed class AnalyticsDbContext(DbContextOptions<AnalyticsDbContext> options) : DbContext(options)
{
    public DbSet<AnalyticsEvent> AnalyticsEvents => Set<AnalyticsEvent>();
    public DbSet<CampaignLink> CampaignLinks => Set<CampaignLink>();
    public DbSet<CampaignSnapshot> CampaignSnapshots => Set<CampaignSnapshot>();
    public DbSet<CampaignRecipient> CampaignRecipients => Set<CampaignRecipient>();
    public DbSet<CampaignExecutiveSummary> CampaignExecutiveSummaries => Set<CampaignExecutiveSummary>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AnalyticsDbContext).Assembly);
    }
}
