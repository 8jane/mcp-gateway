using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace McpGateway.Host.Tests.Infrastructure;

/// <summary>
/// A backend whose health-probe path ("/") always 500s, so YARP's active
/// health check marks it Unhealthy. Any other path counts as a "forwarded"
/// request — used to prove the gateway stops forwarding traffic once the
/// destination is unhealthy, not just that it reports the status.
/// </summary>
public sealed class FailingHealthCheckBackend : IAsyncDisposable
{
    private readonly WebApplication _app;
    private int _forwardedRequestCount;

    private FailingHealthCheckBackend(WebApplication app, string url)
    {
        _app = app;
        Url = url;
    }

    public string Url { get; }
    public int ForwardedRequestCount => _forwardedRequestCount;

    public static async Task<FailingHealthCheckBackend> StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        var app = builder.Build();
        FailingHealthCheckBackend? instance = null;

        app.MapGet("/", (HttpContext ctx) =>
        {
            ctx.Response.StatusCode = 500;
            return Task.CompletedTask;
        });

        app.Map("/{**rest}", (HttpContext ctx) =>
        {
            Interlocked.Increment(ref instance!._forwardedRequestCount);
            return Task.CompletedTask;
        });

        await app.StartAsync();
        instance = new FailingHealthCheckBackend(app, app.Urls.First());
        return instance;
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
