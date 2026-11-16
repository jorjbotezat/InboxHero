using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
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

    public async Task<AnalyzeCsvImportResponse> Handle(
        AnalyzeCsvImportCommand request,
        CancellationToken cancellationToken)
    {
        if (!request.CsvStream.CanRead)
        {
            throw new BadRequestException("CSV stream is unreadable.");
        }

        using var reader = new StreamReader(request.CsvStream, leaveOpen: true);
        using var csv = CreateCsvReader(reader);

        var headers = await ReadValidatedHeadersAsync(csv, cancellationToken);
        var (sampleRows, totalRows) = await ReadSampleRowsAndCountAsync(csv, headers, cancellationToken);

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

    private static CsvReader CreateCsvReader(StreamReader reader) =>
        new(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            TrimOptions = TrimOptions.Trim,
            MissingFieldFound = null,
            HeaderValidated = null,
            BadDataFound = null
        });

    private static async Task<List<string>> ReadValidatedHeadersAsync(
        CsvReader csv,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!await csv.ReadAsync() || !csv.ReadHeader()) // NOSONAR - CsvHelper.CsvReader has no CancellationToken overload or ReadHeaderAsync
        {
            throw new BadRequestException("CSV file does not contain a header row.");
        }

        var headers = new List<string>();
        var seenHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[]? headerRecord = csv.HeaderRecord;

        if (headerRecord is not null)
        {
            foreach (var raw in headerRecord)
            {
                var trimmed = raw?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    continue;
                }

                if (!seenHeaders.Add(trimmed))
                {
                    throw new BadRequestException($"Duplicate CSV column header '{trimmed}' is not supported.");
                }

                headers.Add(trimmed);
            }
        }

        return headers.Count > 0 // NOSONAR
            ? headers
            : throw new BadRequestException("CSV file does not contain any valid column headers.");
    }

    private static async Task<(List<IReadOnlyDictionary<string, string>> SampleRows, int TotalRows)> ReadSampleRowsAndCountAsync(
        CsvReader csv,
        IReadOnlyList<string> headers,
        CancellationToken cancellationToken)
    {
        var sampleRows = new List<IReadOnlyDictionary<string, string>>(MaxSampleRows);
        var totalRows = 0;

        while (await csv.ReadAsync()) // NOSONAR - CsvHelper.CsvReader.ReadAsync has no CancellationToken overload
        {
            cancellationToken.ThrowIfCancellationRequested();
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
        IReadOnlyList<string> headers,
        out Dictionary<string, string> rowValues)
    {
        rowValues = new Dictionary<string, string>(headers.Count, StringComparer.Ordinal);
        var hasAnyValue = false;

        foreach (var header in headers)
        {
            var value = csv.GetField(header)?.Trim() ?? string.Empty;
            if (!string.IsNullOrEmpty(value))
            {
                hasAnyValue = true;
            }

            rowValues[header] = value;
        }

        return hasAnyValue;
    }
}
