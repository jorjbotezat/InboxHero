using System.Diagnostics.CodeAnalysis;

using FluentAssertions;

using InboxHero.Shared.Exports;

using Xunit;

namespace InboxHero.Shared.Tests.Exports;

public sealed class CountingWriteStreamTests
{
    [Fact]
    public void Constructor_WhenInnerIsNull_ThrowsArgumentNullException()
    {
        var act = () => new CountingWriteStream(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void SyncWrites_TrackBytesAndUnsupportedOperationsThrow()
    {
        using var inner = new MemoryStream();
        using var counting = new CountingWriteStream(inner, leaveOpen: true);

        counting.Write([1, 2, 3], 0, 3);
        counting.Write(new ReadOnlySpan<byte>([4, 5]));
        counting.WriteByte(6);
        counting.Flush();

        counting.CanWrite.Should().BeTrue();
        counting.CanRead.Should().BeFalse();
        counting.CanSeek.Should().BeFalse();
        counting.BytesWritten.Should().Be(6);
        counting.Position.Should().Be(6);
        inner.ToArray().Should().Equal(1, 2, 3, 4, 5, 6);

        FluentActions.Invoking(() => counting.Length).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => counting.Position = 0).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => counting.Read(new byte[1], 0, 1)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => counting.Seek(0, SeekOrigin.Begin)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => counting.SetLength(0)).Should().Throw<NotSupportedException>();
    }

    [Fact]
    [SuppressMessage(
        "Performance",
        "CA1835:Prefer the 'Memory'-based overloads for 'ReadAsync' and 'WriteAsync'",
        Justification = "Explicitly exercises CountingWriteStream.WriteAsync(byte[], int, int, CancellationToken) override.")]
    public async Task AsyncWrites_TrackBytesAndPreserveInnerWhenLeaveOpenIsTrue()
    {
        using var inner = new MemoryStream();
        await using (var counting = new CountingWriteStream(inner, leaveOpen: true))
        {
            await counting.WriteAsync([7, 8, 9, 10], 1, 2, CancellationToken.None);
            await counting.WriteAsync(new ReadOnlyMemory<byte>([11, 12]), CancellationToken.None);
            await counting.FlushAsync(CancellationToken.None);

            counting.BytesWritten.Should().Be(4);
        }

        inner.CanWrite.Should().BeTrue();
        inner.ToArray().Should().Equal(8, 9, 11, 12);
    }

    [Fact]
    public void Dispose_WhenLeaveOpenIsFalse_DisposesInnerStream()
    {
        var inner = new MemoryStream();
        var counting = new CountingWriteStream(inner, leaveOpen: false);

        counting.Dispose();

        inner.CanWrite.Should().BeFalse();
    }

    [Fact]
    public async Task DisposeAsync_WhenLeaveOpenIsFalse_DisposesInnerStream()
    {
        var inner = new MemoryStream();
        var counting = new CountingWriteStream(inner, leaveOpen: false);

        await counting.DisposeAsync();

        inner.CanWrite.Should().BeFalse();
    }
}
