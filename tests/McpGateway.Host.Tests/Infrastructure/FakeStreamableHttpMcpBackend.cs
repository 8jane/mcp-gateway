using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace McpGateway.Host.Tests.Infrastructure;

/// <summary>
/// A minimal real Kestrel backend that speaks just enough streamable-HTTP MCP
/// (tools/list, tools/call) to exercise the gateway's tool aggregation layer
/// against a real HTTP round trip instead of a mock.
/// </summary>
public sealed class FakeStreamableHttpMcpBackend : IAsyncDisposable
{
    private readonly WebApplication _app;
    public List<string> ReceivedToolCalls { get; }

    private FakeStreamableHttpMcpBackend(WebApplication app, string url, List<string> receivedToolCalls)
    {
        _app = app;
        Url = url;
        ReceivedToolCalls = receivedToolCalls;
    }

    public string Url { get; }

    public static async Task<FakeStreamableHttpMcpBackend> StartAsync(
        object[] tools, Func<string, JsonElement?, object>? onToolCall = null, bool alwaysFail = false)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        var app = builder.Build();
        var receivedCalls = new List<string>();

        app.MapPost("/mcp", async (HttpContext ctx) =>
        {
            if (alwaysFail)
            {
                ctx.Response.StatusCode = 500;
                return;
            }

            var doc = await JsonDocument.ParseAsync(ctx.Request.Body);
            var root = doc.RootElement;
            var method = root.GetProperty("method").GetString();
            var id = root.TryGetProperty("id", out var idEl) ? idEl.Clone() : (JsonElement?)null;

            object response = method switch
            {
                "tools/list" => new { jsonrpc = "2.0", id, result = new { tools } },
                "tools/call" => HandleToolCall(root, id, receivedCalls, onToolCall),
                _ => new { jsonrpc = "2.0", id, error = new { code = -32601, message = "not found" } }
            };

            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync(JsonSerializer.Serialize(response));
        });

        await app.StartAsync();
        return new FakeStreamableHttpMcpBackend(app, $"{app.Urls.First()}/mcp", receivedCalls);
    }

    private static object HandleToolCall(
        JsonElement root, JsonElement? id, List<string> receivedCalls, Func<string, JsonElement?, object>? onToolCall)
    {
        var toolParams = root.GetProperty("params");
        var name = toolParams.GetProperty("name").GetString()!;
        receivedCalls.Add(name);

        JsonElement? arguments = toolParams.TryGetProperty("arguments", out var argsEl) ? argsEl.Clone() : null;
        var result = onToolCall?.Invoke(name, arguments) ?? new { content = new[] { new { type = "text", text = $"called {name}" } } };
        return new { jsonrpc = "2.0", id, result };
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
