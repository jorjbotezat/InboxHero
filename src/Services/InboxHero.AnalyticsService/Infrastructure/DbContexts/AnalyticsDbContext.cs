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

        if (Database.IsNpgsql())
        {
            modelBuilder.HasPostgresExtension("vector");

            modelBuilder.Entity<CampaignSnapshot>()
                .Property(x => x.Embedding)
                .HasColumnType("vector(768)");

            modelBuilder.Entity<CampaignSnapshot>()
                .HasIndex(x => x.Embedding)
                .HasMethod("hnsw")
                .HasOperators("vector_cosine_ops")
                .HasDatabaseName("IX_CampaignSnapshots_Embedding");
        }
        else
        {
            modelBuilder.Entity<CampaignSnapshot>()
                .Property(x => x.Embedding)
                .HasConversion(
                    v => v == null ? null : JsonSerializer.Serialize(v.ToArray(), (JsonSerializerOptions?)null),
                    json => string.IsNullOrEmpty(json) ? null : new Vector(JsonSerializer.Deserialize<float[]>(json, (JsonSerializerOptions?)null) ?? Array.Empty<float>()));
        }
    }
}
