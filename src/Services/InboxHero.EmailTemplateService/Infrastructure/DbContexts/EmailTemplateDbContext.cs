using InboxHero.EmailTemplateService.Domain;

namespace InboxHero.EmailTemplateService.Infrastructure.DbContexts;

public sealed class EmailTemplateDbContext(DbContextOptions<EmailTemplateDbContext> options) : DbContext(options)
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

            entity.Property(e => e.BeeFreeJsonBlobPath)
                .HasMaxLength(500);

            entity.HasIndex(e => e.TenantId);
            entity.HasIndex(e => new { e.TenantId, e.IsDraft });
            entity.HasIndex(e => new { e.TenantId, e.IsDeleted });
        });

        // OutboxMessage configuration
        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Type)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(e => e.Payload)
                .IsRequired();

            entity.HasIndex(e => new { e.Processed, e.OccurredOn });
            entity.HasIndex(e => e.TenantId);
        });
    }
}
