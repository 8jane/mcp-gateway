using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace McpGateway.Host.Tests.Infrastructure;

/// <summary>
/// A minimal real Kestrel backend that streams Server-Sent Events with a
/// configurable delay between each event, flushing after every write. Used
/// to verify the gateway forwards streaming responses progressively instead
/// of buffering them — WireMock.Net does not support partial/delayed writes
/// within a single response, so a real host is used instead.
/// </summary>
public sealed class SseTestBackend : IAsyncDisposable
{
    private readonly WebApplication _app;

    private SseTestBackend(WebApplication app, string url)
    {
        _app = app;
        Url = url;
    }

    public string Url { get; }

    public static async Task<SseTestBackend> StartAsync(IReadOnlyList<string> events, TimeSpan delayBetweenEvents)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        var app = builder.Build();
        app.MapGet("/stream", async (HttpContext ctx) =>
        {
            ctx.Response.Headers.ContentType = "text/event-stream";
            foreach (var evt in events)
            {
                await ctx.Response.WriteAsync($"data: {evt}\n\n");
                await ctx.Response.Body.FlushAsync();
                if (delayBetweenEvents > TimeSpan.Zero)
                    await Task.Delay(delayBetweenEvents);
            }
        });

        await app.StartAsync();
        return new SseTestBackend(app, app.Urls.First());
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
