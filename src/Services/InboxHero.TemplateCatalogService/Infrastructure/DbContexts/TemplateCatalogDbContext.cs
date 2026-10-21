namespace InboxHero.TemplateCatalogService.Infrastructure.DbContexts;

public class TemplateCatalogDbContext(DbContextOptions<TemplateCatalogDbContext> options) : DbContext(options)
{
    public DbSet<CatalogTemplate> CatalogTemplates => Set<CatalogTemplate>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<CatalogTemplate>(builder =>
        {
            builder.ToTable("CatalogTemplates");

            builder.HasKey(t => t.Id);

            builder.Property(t => t.Slug)
                .IsRequired()
                .HasMaxLength(100);

            builder.HasIndex(t => t.Slug)
                .IsUnique();

            builder.Property(t => t.Name)
                .IsRequired()
                .HasMaxLength(200);

            builder.Property(t => t.Category)
                .IsRequired()
                .HasMaxLength(100);

            builder.HasIndex(t => t.Category);

            builder.Property(t => t.Subject)
                .HasMaxLength(500);

            builder.Property(t => t.Description)
                .HasMaxLength(1000);

            builder.Property(t => t.HtmlBlobPath)
                .IsRequired()
                .HasMaxLength(500);

            builder.Property(t => t.DesignJsonBlobPath)
                .IsRequired()
                .HasMaxLength(500);

            builder.Property(t => t.HasContent)
                .IsRequired();

            builder.Property(t => t.IsActive)
                .IsRequired();

            builder.HasIndex(t => t.IsActive);

            builder.Property(t => t.CreatedAt)
                .IsRequired();

            builder.Property(t => t.Version)
                .IsRequired();
        });
    }
}
