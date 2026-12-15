using System.Buffers.Binary;
using Nirapotta.Core.Ipc;

namespace Nirapotta.Core.Tests;

public class PipeProtocolTests
{
    [Fact]
    public async Task MessageRoundTripsThroughAStream()
    {
        using var stream = new MemoryStream();
        await PipeProtocol.WriteAsync(stream, "hello"u8.ToArray(), CancellationToken.None);
        stream.Position = 0;
        var read = await PipeProtocol.ReadAsync(stream, CancellationToken.None);
        Assert.Equal("hello"u8.ToArray(), read);
    }

    [Fact]
    public async Task LinkReportKeepsTheDateOfAnOldFeed()
    {
        var made = new DateTimeOffset(2026, 9, 1, 2, 17, 0, TimeSpan.Zero);
        var link = new Links.LinkReport(Links.LinkVerdict.NoKnownSigns, "https://example.com", "example.com", "example.com", [], FeedChecked: true, StaleFeedMade: made);
        using var stream = new MemoryStream();
        await PipeProtocol.WriteResponseAsync(stream, new PipeResponse(true, Link: link), CancellationToken.None);
        stream.Position = 0;
        var read = (await PipeProtocol.ReadResponseAsync(stream, CancellationToken.None)).Link!;
        Assert.Equal(made, read.StaleFeedMade);
        Assert.True(read.FeedChecked);
    }

    [Fact]
    public async Task StatusCarriesTheLiveScoreAndTheNewestAlert()
    {
        var at = new DateTimeOffset(2026, 12, 15, 10, 42, 0, TimeSpan.Zero);
        var status = new ServiceStatus("1.0.0", at.AddHours(-1), 500, LastAlertId: 77, LiveScore: 58, LiveScoreAt: at, Watching: true);
        using var stream = new MemoryStream();
        await PipeProtocol.WriteResponseAsync(stream, new PipeResponse(true, Status: status), CancellationToken.None);
        stream.Position = 0;
        Assert.Equal(status, (await PipeProtocol.ReadResponseAsync(stream, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task AssessmentKeepsWhetherTheThreatListWasUsed()
    {
        var made = new DateTimeOffset(2026, 9, 1, 2, 17, 0, TimeSpan.Zero);
        var assessment = new Rules.Assessment(90, [], 12, 40, FeedChecked: true, StaleFeedMade: made);
        using var stream = new MemoryStream();
        await PipeProtocol.WriteResponseAsync(stream, new PipeResponse(true, Assessment: assessment), CancellationToken.None);
        stream.Position = 0;
        var read = (await PipeProtocol.ReadResponseAsync(stream, CancellationToken.None)).Assessment!;
        Assert.True(read.FeedChecked);
        Assert.Equal(made, read.StaleFeedMade);
    }

    [Fact]
    public async Task RefusesToWriteOversizedMessage()
    {
        using var stream = new MemoryStream();
        var big = new byte[PipeProtocol.MaxMessageBytes + 1];
        await Assert.ThrowsAsync<InvalidDataException>(() => PipeProtocol.WriteAsync(stream, big, CancellationToken.None));
        Assert.Equal(0, stream.Length);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(PipeProtocol.MaxMessageBytes + 1)]
    [InlineData(int.MaxValue)]
    public async Task RejectsHostileLengthHeaderWithoutAllocating(int declared)
    {
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, declared);
        using var stream = new MemoryStream(header);
        await Assert.ThrowsAsync<InvalidDataException>(() => PipeProtocol.ReadAsync(stream, CancellationToken.None));
    }

    [Fact]
    public async Task TruncatedMessageThrowsEndOfStream()
    {
        var bytes = new byte[4 + 2];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, 10);
        using var stream = new MemoryStream(bytes);
        await Assert.ThrowsAsync<EndOfStreamException>(() => PipeProtocol.ReadAsync(stream, CancellationToken.None));
    }
}
