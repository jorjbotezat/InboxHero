using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;
using InboxHero.Shared.AI;
using Microsoft.Extensions.AI;
using Pgvector;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public static class CsvVectorSeedInitializer
{
    private static readonly (string Header, string TargetFieldName)[] GlobalSeeds =
    [
        ("email", "email"),
        ("email address", "email"),
        ("e-mail", "email"),
        ("contact email", "email"),
        ("first name", "firstName"),
        ("firstname", "firstName"),
        ("given name", "firstName"),
        ("last name", "lastName"),
        ("lastname", "lastName"),
        ("surname", "lastName"),
        ("family name", "lastName"),
        ("phone", "phoneNumber"),
        ("phone number", "phoneNumber"),
        ("mobile", "phoneNumber"),
        ("telephone", "phoneNumber"),
        ("company", "company"),
        ("organization", "company"),
        ("company name", "company"),
        ("job title", "jobTitle"),
        ("title", "jobTitle"),
        ("role", "jobTitle"),
        ("position", "jobTitle")
    ];

    public static async Task EnsureInitializedAsync(
        CsvColumnVectorDbContext dbContext,
        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (dbContext.Database.IsNpgsql())
        {
            await dbContext.Database.ExecuteSqlRawAsync("CREATE EXTENSION IF NOT EXISTS vector;", cancellationToken);
        }

        await dbContext.Database.EnsureCreatedAsync(cancellationToken);

        var hasGlobalSeeds = await dbContext.CsvColumnMappingVectors
            .AnyAsync(v => v.TenantId == null, cancellationToken);

        if (hasGlobalSeeds)
        {
            return;
        }

        var headers = GlobalSeeds.Select(s => s.Header).ToList();
        var embeddings = await embeddingGenerator.GenerateAsync(headers, cancellationToken: cancellationToken);

        for (var i = 0; i < GlobalSeeds.Length; i++)
        {
            var (header, targetField) = GlobalSeeds[i];
            dbContext.CsvColumnMappingVectors.Add(new CsvColumnMappingVector
            {
                TenantId = null,
                NormalizedHeader = DeterministicEmbeddingHelper.NormalizeHeaderText(header),
                RawHeaderExample = header,
                TargetKind = CsvTargetFieldKind.StandardField,
                TargetFieldName = targetField,
                Embedding = new Vector(embeddings[i].Vector.ToArray()),
                IsUserConfirmed = true,
                UpdatedAt = DateTimeOffset.UtcNow
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded {Count} global CSV column vector mappings.", GlobalSeeds.Length);
    }
}
