using System.Text;
using McpGateway.Host.Services;

namespace McpGateway.Host.Tests;

public class SseParsingTests
{
    private static StreamReader ReaderFor(string text) =>
        new(new MemoryStream(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public async Task ReadNextEventAsync_EmptyStream_ReturnsNull()
    {
        using var reader = ReaderFor("");

        var evt = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);

        Assert.Null(evt);
    }

    [Fact]
    public async Task ReadNextEventAsync_OnlyBlankLines_ReturnsNull()
    {
        using var reader = ReaderFor("\n\n\n");

        var evt = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);

        Assert.Null(evt);
    }

    [Fact]
    public async Task ReadNextEventAsync_DataLineNoEventType_DefaultsToMessage()
    {
        using var reader = ReaderFor("data: hello\n\n");

        var evt = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);

        Assert.Equal("message", evt!.Value.EventType);
        Assert.Equal("hello", evt.Value.Data);
    }

    [Fact]
    public async Task ReadNextEventAsync_ExplicitEventType_IsReturned()
    {
        using var reader = ReaderFor("event: ping\ndata: hello\n\n");

        var evt = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);

        Assert.Equal("ping", evt!.Value.EventType);
        Assert.Equal("hello", evt.Value.Data);
    }

    [Fact]
    public async Task ReadNextEventAsync_MultipleDataLines_AreJoinedWithNewline()
    {
        using var reader = ReaderFor("data: line one\ndata: line two\ndata: line three\n\n");

        var evt = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);

        Assert.Equal("line one\nline two\nline three", evt!.Value.Data);
    }

    [Fact]
    public async Task ReadNextEventAsync_DataWithoutSpaceAfterColon_IsStillParsed()
    {
        using var reader = ReaderFor("data:hello\n\n");

        var evt = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);

        Assert.Equal("hello", evt!.Value.Data);
    }

    [Fact]
    public async Task ReadNextEventAsync_UnrecognizedFieldLines_AreIgnored()
    {
        // ':' comment lines and "id:" lines are valid SSE but carry no data;
        // the parser should skip over them without disrupting the event.
        using var reader = ReaderFor(": keepalive\nid: 42\nevent: ping\ndata: hello\n\n");

        var evt = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);

        Assert.Equal("ping", evt!.Value.EventType);
        Assert.Equal("hello", evt.Value.Data);
    }

    [Fact]
    public async Task ReadNextEventAsync_NoTrailingBlankLine_StillReturnsEventAtEndOfStream()
    {
        using var reader = ReaderFor("data: hello");

        var evt = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);

        Assert.Equal("hello", evt!.Value.Data);
    }

    [Fact]
    public async Task ReadNextEventAsync_ReadsOneEventAtATime_AdvancingThroughTheStream()
    {
        using var reader = ReaderFor("data: first\n\ndata: second\n\n");

        var first = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);
        var second = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);
        var third = await SseParsing.ReadNextEventAsync(reader, CancellationToken.None);

        Assert.Equal("first", first!.Value.Data);
        Assert.Equal("second", second!.Value.Data);
        Assert.Null(third);
    }

    [Fact]
    public async Task ReadFirstDataEventAsync_ReturnsOnlyTheDataOfTheFirstEvent()
    {
        using var reader = ReaderFor("data: first\n\ndata: second\n\n");

        var data = await SseParsing.ReadFirstDataEventAsync(reader, CancellationToken.None);

        Assert.Equal("first", data);
    }

    [Fact]
    public async Task ReadFirstDataEventAsync_EmptyStream_ReturnsNull()
    {
        using var reader = ReaderFor("");

        var data = await SseParsing.ReadFirstDataEventAsync(reader, CancellationToken.None);

        Assert.Null(data);
    }
}
