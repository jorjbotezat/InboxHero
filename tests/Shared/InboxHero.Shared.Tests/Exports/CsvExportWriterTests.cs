namespace InboxHero.Shared.Tests.Exports;

public sealed class CsvExportWriterTests
{
    [Fact]
    public async Task WriteHeaderAndRows_EmitsUtf8BomAndRfc4180CrLf()
    {
        using var stream = new MemoryStream();
        await using (var writer = new CsvExportWriter(stream, leaveOpen: true))
        {
            await writer.WriteHeaderAsync(["Email", "Name", "Notes"], TestContext.Current.CancellationToken);
            await writer.WriteRowAsync(["alice@example.com", "Alice, Jr.", "Said \"hello\"\nworld"], TestContext.Current.CancellationToken);
            await writer.WriteRowAsync(["bob@example.com", null, "plain"], TestContext.Current.CancellationToken);
            await writer.FlushAsync(TestContext.Current.CancellationToken);

            writer.RowsWritten.Should().Be(2);
        }

        var bytes = stream.ToArray();
        bytes.Length.Should().BeGreaterThanOrEqualTo(3);
        bytes[..3].Should().Equal(0xEF, 0xBB, 0xBF);

        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        text.Should().Be(
            "Email,Name,Notes\r\n" +
            "alice@example.com,\"Alice, Jr.\",\"Said \"\"hello\"\"\nworld\"\r\n" +
            "bob@example.com,,plain\r\n");
    }

    [Theory]
    [InlineData("=SUM(A1:A2)", "'=SUM(A1:A2)")]
    [InlineData("+1+2", "'+1+2")]
    [InlineData("-cmd|' /C calc'!A0", "'-cmd|' /C calc'!A0")]
    [InlineData("@HYPERLINK(\"http://evil\")", "\"'@HYPERLINK(\"\"http://evil\"\")\"")]
    [InlineData("\t1+1", "'\t1+1")]
    [InlineData("\r=1+1", "\"'\r=1+1\"")]
    public void EscapeField_NeutralizesFormulaTriggers(string input, string expected) =>
        CsvExportWriter.EscapeField(input).Should().Be(expected);

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("plain", "plain")]
    [InlineData("has,comma", "\"has,comma\"")]
    [InlineData("has\"quote", "\"has\"\"quote\"")]
    [InlineData("line1\nline2", "\"line1\nline2\"")]
    public void EscapeField_AppliesRfc4180Quoting(string? input, string expected) =>
        CsvExportWriter.EscapeField(input).Should().Be(expected);

    [Fact]
    public async Task DisposeAsync_PreventsSubsequentWrites_AndIsIdempotent()
    {
        using var stream = new MemoryStream();
        var writer = new CsvExportWriter(stream, leaveOpen: true);

        await writer.DisposeAsync();
        await writer.DisposeAsync();

        var actHeader = () => writer.WriteHeaderAsync(["A"]);
        var actRow = () => writer.WriteRowAsync(["1"]);
        var actFlush = () => writer.FlushAsync();

        await actHeader.Should().ThrowAsync<ObjectDisposedException>();
        await actRow.Should().ThrowAsync<ObjectDisposedException>();
        await actFlush.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        using var stream = new MemoryStream();
        var writer = new CsvExportWriter(stream, leaveOpen: true);

        writer.Dispose();
        writer.Dispose();

        stream.CanWrite.Should().BeTrue();
    }
}
