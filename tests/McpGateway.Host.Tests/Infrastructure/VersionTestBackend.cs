using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace McpGateway.Host.Tests.Infrastructure;

/// <summary>
/// A minimal real Kestrel backend that identifies itself by a fixed label on
/// every request, used to verify the gateway's version-affinity routing picks
/// the correct backend for a given X-MCP-Server-Version.
/// </summary>
public sealed class VersionTestBackend : IAsyncDisposable
{
    private readonly WebApplication _app;

    private VersionTestBackend(WebApplication app, string url)
    {
        _app = app;
        Url = url;
    }

    public string Url { get; }

    public static async Task<VersionTestBackend> StartAsync(string label)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        var app = builder.Build();
        app.MapGet("/which", () => label);

        await app.StartAsync();
        return new VersionTestBackend(app, app.Urls.First());
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
