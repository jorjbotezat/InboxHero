using System.Buffers;
using System.Text;

namespace InboxHero.Shared.Exports;

/// <summary>
/// Streaming UTF-8 BOM RFC 4180 CSV writer with spreadsheet formula-injection neutralization.
/// </summary>
public sealed class CsvExportWriter : IAsyncDisposable, IDisposable
{
    private const string CrLf = "\r\n";
    private static readonly SearchValues<char> QuotingChars = SearchValues.Create(",\"\r\n");

    private readonly StreamWriter _writer;
    private bool _disposed;

    public CsvExportWriter(Stream stream, bool leaveOpen = true)
    {
        ArgumentNullException.ThrowIfNull(stream);

        _writer = new StreamWriter(
            stream,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
            bufferSize: 16384,
            leaveOpen: leaveOpen);
    }

    public long RowsWritten { get; private set; }

    public async Task WriteHeaderAsync(IReadOnlyList<string> headers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await WriteFormattedLineAsync(headers, cancellationToken);
    }

    public async Task WriteRowAsync(IReadOnlyList<string?> values, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await WriteFormattedLineAsync(values, cancellationToken);
        RowsWritten++;
    }

    public Task FlushAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _writer.FlushAsync(cancellationToken);
    }

    public static string EscapeField(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var neutralized = IsFormulaTrigger(value[0]) ? $"'{value}" : value;
        var requiresQuotes = neutralized.AsSpan().IndexOfAny(QuotingChars) >= 0;

        if (!requiresQuotes)
        {
            return neutralized;
        }

        return $"\"{neutralized.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _writer.FlushAsync();
        await _writer.DisposeAsync();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _writer.Flush();
        _writer.Dispose();
    }

    private async Task WriteFormattedLineAsync(
        IReadOnlyList<string?> fields,
        CancellationToken cancellationToken)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(EscapeField(fields[i]));
        }

        sb.Append(CrLf);
        await _writer.WriteAsync(sb.ToString().AsMemory(), cancellationToken);
    }

    private static bool IsFormulaTrigger(char firstChar) =>
        firstChar is '=' or '+' or '-' or '@' or '\t' or '\r';
}
