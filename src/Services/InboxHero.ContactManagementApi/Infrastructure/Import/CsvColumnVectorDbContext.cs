using System.Text.Json;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class CsvColumnVectorDbContext(DbContextOptions<CsvColumnVectorDbContext> options) : DbContext(options)
{
    public const int EmbeddingDimensions = 768;

    public DbSet<CsvColumnMappingVector> CsvColumnMappingVectors => Set<CsvColumnMappingVector>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var entity = modelBuilder.Entity<CsvColumnMappingVector>();
        entity.ToTable("CsvColumnMappingVectors");
        entity.HasKey(x => x.Id);

        entity.Property(x => x.TenantId);
        entity.Property(x => x.NormalizedHeader).HasMaxLength(200).IsRequired();
        entity.Property(x => x.RawHeaderExample).HasMaxLength(200).IsRequired();
        entity.Property(x => x.TargetKind).HasConversion<string>().HasMaxLength(50).IsRequired();
        entity.Property(x => x.TargetFieldName).HasMaxLength(100).IsRequired();
        entity.Property(x => x.SuggestedFieldType).HasConversion<string>().HasMaxLength(30);
        entity.Property(x => x.IsUserConfirmed);
        entity.Property(x => x.UpdatedAt);

        if (Database.IsNpgsql())
        {
            modelBuilder.HasPostgresExtension("vector");

            entity.Property(x => x.Embedding)
                .HasColumnType($"vector({EmbeddingDimensions})")
                .IsRequired();

            entity.HasIndex(x => x.Embedding)
                .HasMethod("hnsw")
                .HasOperators("vector_cosine_ops");
        }
        else
        {
            // Store as JSON string when running on EF Core InMemory provider in tests to avoid EF11 primitive collection converter composition.
            entity.Property(x => x.Embedding)
                .HasConversion(
                    v => JsonSerializer.Serialize(v.ToArray(), (JsonSerializerOptions?)null),
                    json => new Pgvector.Vector(JsonSerializer.Deserialize<float[]>(json, (JsonSerializerOptions?)null) ?? Array.Empty<float>()))
                .IsRequired();
        }

        entity.HasIndex(x => new { x.TenantId, x.NormalizedHeader });
    }
}
