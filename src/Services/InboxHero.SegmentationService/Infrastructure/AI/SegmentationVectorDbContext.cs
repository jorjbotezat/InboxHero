namespace InboxHero.SegmentationService.Infrastructure.AI;

public sealed class SegmentationVectorDbContext(DbContextOptions<SegmentationVectorDbContext> options)
    : DbContext(options)
{
    public const int EmbeddingDimensions = DeterministicEmbeddingHelper.DefaultDimensions;

    public DbSet<SegmentPromptVector> SegmentPromptVectors => Set<SegmentPromptVector>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var entity = modelBuilder.Entity<SegmentPromptVector>();
        entity.ToTable("SegmentPromptVectors");
        entity.HasKey(x => x.Id);

        entity.Property(x => x.TenantId);
        entity.Property(x => x.NormalizedPrompt).HasMaxLength(1000).IsRequired();
        entity.Property(x => x.PromptText).HasMaxLength(1000).IsRequired();
        entity.Property(x => x.IsUserConfirmed);
        entity.Property(x => x.UpdatedAt);

        entity.HasIndex(x => new { x.TenantId, x.NormalizedPrompt })
            .HasDatabaseName("IX_SegmentPromptVectors_TenantId_NormalizedPrompt");

        ConfigureProviderColumns(modelBuilder, entity, Database.IsNpgsql());
    }

    private static void ConfigureProviderColumns(
        ModelBuilder modelBuilder,
        EntityTypeBuilder<SegmentPromptVector> entity,
        bool isNpgsql)
    {
        if (isNpgsql)
        {
            modelBuilder.HasPostgresExtension("vector");

            entity.Property(x => x.CriteriaJson)
                .HasColumnType("jsonb")
                .IsRequired();

            entity.Property(x => x.Embedding)
                .HasColumnType($"vector({EmbeddingDimensions})")
                .IsRequired();

            entity.HasIndex(x => x.Embedding)
                .HasMethod("hnsw")
                .HasOperators("vector_cosine_ops")
                .HasDatabaseName("IX_SegmentPromptVectors_Embedding");
            return;
        }

        entity.Property(x => x.CriteriaJson).IsRequired();

        // Store as JSON string when running on EF Core InMemory provider in tests to avoid EF11 primitive collection converter composition.
        entity.Property(x => x.Embedding)
            .HasConversion(
                v => JsonSerializer.Serialize(v.ToArray(), (JsonSerializerOptions?)null),
                json => new Pgvector.Vector(JsonSerializer.Deserialize<float[]>(json, (JsonSerializerOptions?)null) ?? Array.Empty<float>()))
            .IsRequired();
    }
}
