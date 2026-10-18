using InboxHero.EmailTemplateService.Domain;

namespace InboxHero.EmailTemplateService.Infrastructure.DbContexts;

public sealed class EmailTemplateDbContext(DbContextOptions<EmailTemplateDbContext> options) : DbContext(options), IOutboxDbContext
{
    public DbSet<EmailTemplate> EmailTemplates => Set<EmailTemplate>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // EmailTemplate configuration
        modelBuilder.Entity<EmailTemplate>(entity =>
        {
            entity.HasKey(e => new { e.Id, e.TenantId });

            entity.Property(e => e.Name)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(e => e.Subject)
                .HasMaxLength(500);

            entity.Property(e => e.Description)
                .HasMaxLength(1000);

            entity.Property(e => e.HtmlBlobPath)
                .IsRequired()
                .HasMaxLength(500);

            entity.Property(e => e.DesignJsonBlobPath)
                .HasMaxLength(500);

            entity.Property(e => e.HasContent)
                .IsRequired()
                .HasDefaultValue(false);

            entity.Property(e => e.ThumbnailBlobPath)
                .HasMaxLength(500);

            entity.HasIndex(e => e.TenantId);
            entity.HasIndex(e => new { e.TenantId, e.IsDraft });
            entity.HasIndex(e => new { e.TenantId, e.IsDeleted });
        });

        // OutboxMessage configuration — shared schema + indexes
        new OutboxMessageEntitySqlTypeConfiguration().Configure(
            modelBuilder.Entity<OutboxMessage>());
    }
}
