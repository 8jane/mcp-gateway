using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using McpGateway.Host.Models;
using McpGateway.Host.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace McpGateway.Host.Tests;

public class ToolAggregationTests : IAsyncDisposable
{
    private readonly WebApplicationFactory<Program> _factory = new();

    [Fact]
    public async Task PostVirtualServers_DuplicateEffectiveNames_ReturnsBadRequest()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/virtual-servers", new VirtualServerConfig
        {
            Id = "vs1",
            ToolMappings =
            [
                new ToolMapping { BackendServerId = "a", ToolName = "search" },
                new ToolMapping { BackendServerId = "b", ToolName = "search" }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ToolsList_MergesAcrossBackends_WithAliasRenaming()
    {
        await using var backendA = await FakeStreamableHttpMcpBackend.StartAsync(
            tools: [new { name = "search", description = "search A", inputSchema = new { type = "object" } }]);
        await using var backendB = await FakeStreamableHttpMcpBackend.StartAsync(
            tools: [new { name = "search", description = "search B", inputSchema = new { type = "object" } }]);

        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "a", Url = backendA.Url });
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "b", Url = backendB.Url });
        await client.PostAsJsonAsync("/api/virtual-servers", new VirtualServerConfig
        {
            Id = "vs1",
            ToolMappings =
            [
                new ToolMapping { BackendServerId = "a", ToolName = "search", Alias = "search_a" },
                new ToolMapping { BackendServerId = "b", ToolName = "search", Alias = "search_b" }
            ]
        });

        var response = await client.PostAsJsonAsync("/virtual/vs1/mcp", new JsonRpcRequest { Method = "tools/list" });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var tools = body.GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(t => t.GetProperty("name").GetString())
            .OrderBy(n => n)
            .ToList();

        Assert.Equal(["search_a", "search_b"], tools);
    }

    [Fact]
    public async Task ToolsCall_RoutesToCorrectBackend_AndRewritesOriginalName()
    {
        await using var backendA = await FakeStreamableHttpMcpBackend.StartAsync(
            tools: [new { name = "search", description = "search A", inputSchema = new { type = "object" } }]);
        await using var backendB = await FakeStreamableHttpMcpBackend.StartAsync(
            tools: [new { name = "search", description = "search B", inputSchema = new { type = "object" } }]);

        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "a", Url = backendA.Url });
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "b", Url = backendB.Url });
        await client.PostAsJsonAsync("/api/virtual-servers", new VirtualServerConfig
        {
            Id = "vs1",
            ToolMappings =
            [
                new ToolMapping { BackendServerId = "a", ToolName = "search", Alias = "search_a" },
                new ToolMapping { BackendServerId = "b", ToolName = "search", Alias = "search_b" }
            ]
        });

        var callParams = JsonSerializer.SerializeToElement(new { name = "search_b", arguments = new { query = "x" } });
        var response = await client.PostAsJsonAsync(
            "/virtual/vs1/mcp", new JsonRpcRequest { Method = "tools/call", Params = callParams });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(backendA.ReceivedToolCalls);
        Assert.Equal(["search"], backendB.ReceivedToolCalls);
    }

    [Fact]
    public async Task ToolsCall_UnknownToolName_ReturnsJsonRpcError()
    {
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/virtual-servers", new VirtualServerConfig { Id = "vs1" });

        var callParams = JsonSerializer.SerializeToElement(new { name = "does-not-exist" });
        var response = await client.PostAsJsonAsync(
            "/virtual/vs1/mcp", new JsonRpcRequest { Method = "tools/call", Params = callParams });

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonRpcErrorCodes.MethodNotFound, body.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task ToolsList_OneBackendDown_StillReturnsTheOtherBackendsTools()
    {
        await using var healthy = await FakeStreamableHttpMcpBackend.StartAsync(
            tools: [new { name = "search", description = "ok", inputSchema = new { type = "object" } }]);
        await using var down = await FakeStreamableHttpMcpBackend.StartAsync(tools: [], alwaysFail: true);

        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "healthy", Url = healthy.Url });
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "down", Url = down.Url });
        await client.PostAsJsonAsync("/api/virtual-servers", new VirtualServerConfig
        {
            Id = "vs1",
            ToolMappings =
            [
                new ToolMapping { BackendServerId = "healthy", ToolName = "search" },
                new ToolMapping { BackendServerId = "down", ToolName = "broken" }
            ]
        });

        var response = await client.PostAsJsonAsync("/virtual/vs1/mcp", new JsonRpcRequest { Method = "tools/list" });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var tools = body.GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(t => t.GetProperty("name").GetString())
            .ToList();

        Assert.Equal(["search"], tools);
    }

    [Fact]
    public async Task ToolsCall_BackendUnreachable_ReturnsJsonRpcErrorInsteadOfThrowing()
    {
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "gone", Url = "http://127.0.0.1:1" });
        await client.PostAsJsonAsync("/api/virtual-servers", new VirtualServerConfig
        {
            Id = "vs1",
            ToolMappings = [new ToolMapping { BackendServerId = "gone", ToolName = "search" }]
        });

        var callParams = JsonSerializer.SerializeToElement(new { name = "search" });
        var response = await client.PostAsJsonAsync(
            "/virtual/vs1/mcp", new JsonRpcRequest { Method = "tools/call", Params = callParams });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonRpcErrorCodes.InternalError, body.GetProperty("error").GetProperty("code").GetInt32());
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();
}
