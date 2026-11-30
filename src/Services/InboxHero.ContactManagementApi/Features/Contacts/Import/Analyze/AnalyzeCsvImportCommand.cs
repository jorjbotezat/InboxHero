using System.Globalization;

using CsvHelper;

using InboxHero.ContactManagementApi.Infrastructure.Import;

namespace InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;

public sealed record AnalyzeCsvImportCommand(
    Guid TenantId,
    string FileName,
    Stream CsvStream
) : IRequest<AnalyzeCsvImportResponse>;

public sealed class AnalyzeCsvImportCommandHandler(
    ContactManagementDbContext dbContext,
    ICsvColumnAiMapper aiMapper) : IRequestHandler<AnalyzeCsvImportCommand, AnalyzeCsvImportResponse>
{
    private const int MaxSampleRows = 5;

    private static readonly CsvReaderOptions CsvOptions = new()
    {
        Separator = ',',
        FormatProvider = CultureInfo.InvariantCulture,
        TrimWhitespace = true,
        MissingField = CsvMissingFieldHandling.ReturnEmpty,
        MalformedData = CsvMalformedDataHandling.Recover,
        FieldCountMismatch = CsvFieldCountHandling.Allow
    };

    public async Task<AnalyzeCsvImportResponse> Handle(
        AnalyzeCsvImportCommand request,
        CancellationToken cancellationToken)
    {
        if (!request.CsvStream.CanRead)
        {
            throw new BadRequestException("CSV stream is unreadable.");
        }

        await using var csv = CsvReader.Create(request.CsvStream, CsvOptions, leaveOpen: true);

        var headerColumns = await ReadValidatedHeadersAsync(csv, cancellationToken);
        var headers = headerColumns.Select(h => h.Name).ToList();
        var (sampleRows, totalRows) = await ReadSampleRowsAndCountAsync(csv, headerColumns, cancellationToken);

        var schema = await dbContext.ContactSchemas.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken);

        var proposedMappings = await aiMapper.ProposeMappingsAsync(
            request.TenantId, headers, sampleRows, schema, cancellationToken);

        return new AnalyzeCsvImportResponse(
            string.IsNullOrWhiteSpace(request.FileName) ? "contacts.csv" : request.FileName,
            totalRows,
            headers,
            sampleRows,
            proposedMappings,
            schema?.Fields ?? []);
    }

    private static async Task<List<(string Name, int Index)>> ReadValidatedHeadersAsync(
        CsvReader csv,
        CancellationToken cancellationToken)
    {
        await csv.ReadHeaderAsync(cancellationToken);
        if (csv.Headers.Count == 0)
        {
            throw new BadRequestException("CSV file does not contain a header row.");
        }

        var headers = new List<(string Name, int Index)>(csv.Headers.Count);
        var seenHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < csv.Headers.Count; i++)
        {
            var trimmed = csv.Headers[i]?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                continue;
            }

            if (!seenHeaders.Add(trimmed))
            {
                throw new BadRequestException($"Duplicate CSV column header '{trimmed}' is not supported.");
            }

            headers.Add((trimmed, i));
        }

        return headers.Count > 0 // NOSONAR
            ? headers
            : throw new BadRequestException("CSV file does not contain any valid column headers.");
    }

    private static async Task<(List<IReadOnlyDictionary<string, string>> SampleRows, int TotalRows)> ReadSampleRowsAndCountAsync(
        CsvReader csv,
        IReadOnlyList<(string Name, int Index)> headers,
        CancellationToken cancellationToken)
    {
        var sampleRows = new List<IReadOnlyDictionary<string, string>>(MaxSampleRows);
        var totalRows = 0;

        while (await csv.ReadAsync(cancellationToken))
        {
            if (!TryReadRowValues(csv, headers, out var rowValues))
            {
                continue;
            }

            totalRows++;
            if (sampleRows.Count < MaxSampleRows)
            {
                sampleRows.Add(rowValues);
            }
        }

        return totalRows > 0
            ? (sampleRows, totalRows)
            : throw new BadRequestException("CSV file does not contain any data rows.");
    }

    private static bool TryReadRowValues(
        CsvReader csv,
        IReadOnlyList<(string Name, int Index)> headers,
        out Dictionary<string, string> rowValues)
    {
        rowValues = new Dictionary<string, string>(headers.Count, StringComparer.Ordinal);
        var hasAnyValue = false;

        foreach (var (name, index) in headers)
        {
            var value = csv.GetString(index).Trim();
            if (!string.IsNullOrEmpty(value))
            {
                hasAnyValue = true;
            }

            rowValues[name] = value;
        }

        return hasAnyValue;
    }
}
