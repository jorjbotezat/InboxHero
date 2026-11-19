using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public interface ICsvColumnAiMapper
{
    Task<IReadOnlyList<CsvColumnMappingItem>> ProposeMappingsAsync(
        Guid tenantId,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        ContactSchema? schema,
        CancellationToken cancellationToken = default);

    Task LearnUserMappingsAsync(
        Guid tenantId,
        IReadOnlyList<CsvColumnMappingItem> confirmedMappings,
        CancellationToken cancellationToken = default);
}
