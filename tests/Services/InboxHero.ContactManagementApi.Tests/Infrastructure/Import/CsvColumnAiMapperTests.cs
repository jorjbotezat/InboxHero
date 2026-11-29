using System.Text.Json;
using FluentAssertions;
using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
using InboxHero.ContactManagementApi.Infrastructure.Import;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;
using InboxHero.Shared.Contracts.Contacts;
using Microsoft.EntityFrameworkCore;
using InboxHero.Shared.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Pgvector;
using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Infrastructure.Import;

public sealed class CsvColumnAiMapperTests
{
    private static CsvColumnVectorDbContext CreateVectorDbContext(string? dbName = null)
    {
        var options = new DbContextOptionsBuilder<CsvColumnVectorDbContext>()
            .UseInMemoryDatabase(dbName ?? $"VectorDb_{Guid.NewGuid():N}")
            .Options;

        return new CsvColumnVectorDbContext(options);
    }

    private static IEmbeddingGenerator<string, Embedding<float>> CreateDeterministicEmbeddingGenerator()
    {
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator
            .GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var values = callInfo.Arg<IEnumerable<string>>().ToList();
                var embeddings = values
                    .Select(v => new Embedding<float>(DeterministicEmbeddingHelper.GenerateDeterministicVector(v)))
                    .ToList();
                return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(embeddings));
            });

        return generator;
    }

    [Fact]
    public async Task ProposeMappingsAsync_PrioritizesTenantVectorOverGlobalSeedWithoutCallingChatClient()
    {
        await using var vectorDb = CreateVectorDbContext();
        var tenantId = Guid.NewGuid();
        var header = "Work Mail";
        var normalized = DeterministicEmbeddingHelper.NormalizeHeaderText(header);
        var vector = new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector(header));

        vectorDb.CsvColumnMappingVectors.Add(new CsvColumnMappingVector
        {
            Id = Guid.NewGuid(),
            TenantId = null,
            NormalizedHeader = normalized,
            RawHeaderExample = header,
            TargetKind = CsvTargetFieldKind.StandardField,
            TargetFieldName = "email",
            Embedding = vector,
            IsUserConfirmed = false,
            UpdatedAt = DateTimeOffset.UtcNow.AddDays(-5)
        });

        vectorDb.CsvColumnMappingVectors.Add(new CsvColumnMappingVector
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            NormalizedHeader = normalized,
            RawHeaderExample = header,
            TargetKind = CsvTargetFieldKind.ExistingCustomField,
            TargetFieldName = "work_mail_custom",
            SuggestedFieldType = ContactFieldType.String,
            Embedding = vector,
            IsUserConfirmed = true,
            UpdatedAt = DateTimeOffset.UtcNow
        });

        await vectorDb.SaveChangesAsync(TestContext.Current.CancellationToken);

        var schema = new ContactSchema(
            tenantId,
            [new CustomFieldDefinition("work_mail_custom", "Work Mail Custom", ContactFieldType.String)]);

        var chatClient = Substitute.For<IChatClient>();
        var embeddings = CreateDeterministicEmbeddingGenerator();
        var mapper = new CsvColumnAiMapper(vectorDb, chatClient, embeddings, NullLogger<CsvColumnAiMapper>.Instance);

        var samples = new List<IReadOnlyDictionary<string, string>>
        {
            new Dictionary<string, string> { [header] = "ada@work.io" }
        };

        var result = await mapper.ProposeMappingsAsync(tenantId, [header], samples, schema, TestContext.Current.CancellationToken);

        result.Should().ContainSingle();
        result[0].CsvHeader.Should().Be(header);
        result[0].SampleValue.Should().Be("ada@work.io");
        result[0].TargetKind.Should().Be(CsvTargetFieldKind.ExistingCustomField);
        result[0].TargetFieldName.Should().Be("work_mail_custom");
        result[0].Confidence.Should().BeGreaterThanOrEqualTo(0.95);

        await chatClient.DidNotReceiveWithAnyArgs().GetResponseAsync(default!, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ProposeMappingsAsync_CallsChatClientForUnknownHeaders_AndAutoLearnsHighConfidence()
    {
        var dbName = $"VectorDb_{Guid.NewGuid():N}";
        await using var vectorDb = CreateVectorDbContext(dbName);
        var tenantId = Guid.NewGuid();

        var chatClient = Substitute.For<IChatClient>();
        var aiResponseJson = JsonSerializer.Serialize(new
        {
            mappings = new object[]
            {
                new
                {
                    csvHeader = "E-mail Addr",
                    targetKind = "StandardField",
                    targetFieldName = "email",
                    suggestedFieldType = (string?)null,
                    confidence = 0.96,
                    reasoning = "Email column"
                },
                new
                {
                    csvHeader = "Client Tier",
                    targetKind = "NewCustomField",
                    targetFieldName = "client_tier",
                    suggestedFieldType = "String",
                    confidence = 0.90,
                    reasoning = "Tier attribute"
                }
            }
        });

        chatClient
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, aiResponseJson))));

        var embeddings = CreateDeterministicEmbeddingGenerator();
        var mapper = new CsvColumnAiMapper(vectorDb, chatClient, embeddings, NullLogger<CsvColumnAiMapper>.Instance);

        var headers = new[] { "E-mail Addr", "Client Tier" };
        var samples = new List<IReadOnlyDictionary<string, string>>
        {
            new Dictionary<string, string>
            {
                ["E-mail Addr"] = "grace@example.com",
                ["Client Tier"] = "Enterprise"
            }
        };

        var proposed = await mapper.ProposeMappingsAsync(tenantId, headers, samples, schema: null, cancellationToken: TestContext.Current.CancellationToken);

        proposed.Should().HaveCount(2);
        proposed[0].TargetKind.Should().Be(CsvTargetFieldKind.StandardField);
        proposed[0].TargetFieldName.Should().Be("email");
        proposed[1].TargetKind.Should().Be(CsvTargetFieldKind.NewCustomField);
        proposed[1].TargetFieldName.Should().Be("client_tier");
        proposed[1].SuggestedFieldType.Should().Be(ContactFieldType.String);

        var learnedRows = await vectorDb.CsvColumnMappingVectors
            .Where(v => v.TenantId == tenantId)
            .ToListAsync(cancellationToken: TestContext.Current.CancellationToken);

        learnedRows.Should().HaveCount(2);
        learnedRows.Should().OnlyContain(v => !v.IsUserConfirmed);

        // Subsequent import for the same tenant resolves directly via pgvector without calling Gemini again.
        chatClient.ClearReceivedCalls();
        var secondPass = await mapper.ProposeMappingsAsync(tenantId, headers, samples, schema: null, cancellationToken: TestContext.Current.CancellationToken);

        secondPass.Should().HaveCount(2);
        secondPass[0].TargetFieldName.Should().Be("email");
        secondPass[1].TargetFieldName.Should().Be("client_tier");
        await chatClient.DidNotReceiveWithAnyArgs().GetResponseAsync(default!, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ProposeMappingsAsync_FallsBackToHeuristicsAndInfersTypes_WhenChatClientThrows()
    {
        await using var vectorDb = CreateVectorDbContext();
        var tenantId = Guid.NewGuid();

        var chatClient = Substitute.For<IChatClient>();
        chatClient
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns<ChatResponse>(_ => throw new InvalidOperationException("Gemini quota exceeded"));

        var embeddings = CreateDeterministicEmbeddingGenerator();
        var mapper = new CsvColumnAiMapper(vectorDb, chatClient, embeddings, NullLogger<CsvColumnAiMapper>.Instance);

        var headers = new[] { "Primary Email", "Loyalty Points", "Joined At", "Is VIP", "Region" };
        var samples = new List<IReadOnlyDictionary<string, string>>
        {
            new Dictionary<string, string>
            {
                ["Primary Email"] = "a@b.com",
                ["Loyalty Points"] = "42.5",
                ["Joined At"] = "2026-01-15",
                ["Is VIP"] = "true",
                ["Region"] = "EMEA"
            }
        };

        var result = await mapper.ProposeMappingsAsync(tenantId, headers, samples, schema: null, cancellationToken: TestContext.Current.CancellationToken);

        result.Should().HaveCount(5);
        result[0].TargetKind.Should().Be(CsvTargetFieldKind.StandardField);
        result[0].TargetFieldName.Should().Be("email");

        result[1].TargetKind.Should().Be(CsvTargetFieldKind.NewCustomField);
        result[1].TargetFieldName.Should().Be("loyalty_points");
        result[1].SuggestedFieldType.Should().Be(ContactFieldType.Number);

        result[2].TargetKind.Should().Be(CsvTargetFieldKind.NewCustomField);
        result[2].TargetFieldName.Should().Be("joined_at");
        result[2].SuggestedFieldType.Should().Be(ContactFieldType.Date);

        result[3].TargetKind.Should().Be(CsvTargetFieldKind.NewCustomField);
        result[3].TargetFieldName.Should().Be("is_vip");
        result[3].SuggestedFieldType.Should().Be(ContactFieldType.Boolean);

        result[4].TargetKind.Should().Be(CsvTargetFieldKind.NewCustomField);
        result[4].TargetFieldName.Should().Be("region");
        result[4].SuggestedFieldType.Should().Be(ContactFieldType.String);
    }

    [Fact]
    public async Task LearnUserMappingsAsync_PersistsAndUpdatesConfirmedTenantMappings()
    {
        await using var vectorDb = CreateVectorDbContext();
        var tenantId = Guid.NewGuid();
        var header = "Mobile Tel";
        var normalized = DeterministicEmbeddingHelper.NormalizeHeaderText(header);

        vectorDb.CsvColumnMappingVectors.Add(new CsvColumnMappingVector
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            NormalizedHeader = normalized,
            RawHeaderExample = header,
            TargetKind = CsvTargetFieldKind.NewCustomField,
            TargetFieldName = "mobile_tel",
            SuggestedFieldType = ContactFieldType.String,
            Embedding = new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector(header)),
            IsUserConfirmed = false,
            UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-10)
        });
        await vectorDb.SaveChangesAsync(TestContext.Current.CancellationToken);

        var mapper = new CsvColumnAiMapper(
            vectorDb,
            Substitute.For<IChatClient>(),
            CreateDeterministicEmbeddingGenerator(),
            NullLogger<CsvColumnAiMapper>.Instance);

        await mapper.LearnUserMappingsAsync(tenantId, [
                new CsvColumnMappingItem(
                    header,
                    "+1-555-0100",
                    CsvTargetFieldKind.StandardField,
                    "phoneNumber",
                    null,
                    1.0),
                new CsvColumnMappingItem(
                    "Ignored Column",
                    "x",
                    CsvTargetFieldKind.Ignore,
                    null,
                    null,
                    1.0)
            ], TestContext.Current.CancellationToken);

        var persisted = await vectorDb.CsvColumnMappingVectors
            .Where(v => v.TenantId == tenantId)
            .ToListAsync(cancellationToken: TestContext.Current.CancellationToken);

        persisted.Should().ContainSingle();
        persisted[0].NormalizedHeader.Should().Be(normalized);
        persisted[0].TargetKind.Should().Be(CsvTargetFieldKind.StandardField);
        persisted[0].TargetFieldName.Should().Be("phoneNumber");
        persisted[0].IsUserConfirmed.Should().BeTrue();
    }
}
