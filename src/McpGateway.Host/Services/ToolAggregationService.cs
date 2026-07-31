using System.Text.Json;
using System.Text.Json.Nodes;
using McpGateway.Host.Models;
using Microsoft.Extensions.Caching.Memory;

namespace McpGateway.Host.Services;

public class ToolAggregationService(
    McpServerStore serverStore,
    McpBackendClientFactory clientFactory,
    IMemoryCache cache,
    ILogger<ToolAggregationService> logger)
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Returns the merged, alias-renamed tool definitions for a virtual server,
    /// fetched live from each distinct backend it maps to. Results are cached for
    /// 60s per virtual server; a backend that fails to respond has its tools
    /// omitted from this call (not the whole response) so one bad backend doesn't
    /// take the virtual server down.
    /// </summary>
    public async Task<List<JsonNode>> ListToolsAsync(VirtualServerConfig virtualServer, CancellationToken ct)
    {
        var cacheKey = $"tools_enriched:{virtualServer.Id}";
        if (cache.TryGetValue(cacheKey, out List<JsonNode>? cached) && cached is not null)
            return cached;

        var result = new List<JsonNode>();

        foreach (var group in virtualServer.ToolMappings.GroupBy(m => m.BackendServerId))
        {
            var backend = serverStore.GetServers().FirstOrDefault(s => s.Id == group.Key);
            if (backend is null)
            {
                logger.LogWarning(
                    "Virtual server {VirtualServerId} maps to unknown backend {BackendId}",
                    virtualServer.Id, group.Key);
                continue;
            }

            List<JsonElement> backendTools;
            try
            {
                backendTools = await FetchBackendToolsAsync(backend, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex, "Failed to fetch tools/list from backend {BackendId} for virtual server {VirtualServerId}",
                    backend.Id, virtualServer.Id);
                continue;
            }

            foreach (var mapping in group)
            {
                var match = backendTools.FirstOrDefault(t =>
                    t.TryGetProperty("name", out var nameEl) && nameEl.GetString() == mapping.ToolName);
                if (match.ValueKind is JsonValueKind.Undefined)
                    continue;

                var toolNode = JsonNode.Parse(match.GetRawText())!.AsObject();
                toolNode["name"] = mapping.EffectiveName;
                result.Add(toolNode);
            }
        }

        cache.Set(cacheKey, result, CacheTtl);
        return result;
    }

    public async Task<JsonRpcResponse> CallToolAsync(
        VirtualServerConfig virtualServer, string effectiveToolName, JsonElement? callParams, JsonElement? callerId, CancellationToken ct)
    {
        var mapping = virtualServer.ToolMappings.FirstOrDefault(m => m.EffectiveName == effectiveToolName);
        if (mapping is null)
        {
            return new JsonRpcResponse
            {
                Id = callerId,
                Error = new JsonRpcError { Code = JsonRpcErrorCodes.MethodNotFound, Message = $"Unknown tool '{effectiveToolName}'." }
            };
        }

        var backend = serverStore.GetServers().FirstOrDefault(s => s.Id == mapping.BackendServerId);
        if (backend is null)
        {
            return new JsonRpcResponse
            {
                Id = callerId,
                Error = new JsonRpcError { Code = JsonRpcErrorCodes.InternalError, Message = $"Backend server '{mapping.BackendServerId}' is not registered." }
            };
        }

        var client = clientFactory.For(backend.Transport);
        var request = new JsonRpcRequest
        {
            Method = "tools/call",
            Params = RewriteToolName(callParams, mapping.ToolName),
            Id = JsonSerializer.SerializeToElement(Guid.NewGuid().ToString())
        };

        JsonRpcResponse response;
        try
        {
            response = await client.SendAsync(backend.Url, request, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "tools/call to backend {BackendId} failed for virtual server {VirtualServerId}", backend.Id, virtualServer.Id);
            return new JsonRpcResponse
            {
                Id = callerId,
                Error = new JsonRpcError { Code = JsonRpcErrorCodes.InternalError, Message = $"Backend '{backend.Id}' is unreachable." }
            };
        }

        response.Id = callerId;
        return response;
    }

    private async Task<List<JsonElement>> FetchBackendToolsAsync(McpServerConfig backend, CancellationToken ct)
    {
        var client = clientFactory.For(backend.Transport);
        var request = new JsonRpcRequest
        {
            Method = "tools/list",
            Id = JsonSerializer.SerializeToElement(Guid.NewGuid().ToString())
        };

        var response = await client.SendAsync(backend.Url, request, ct);
        if (response.Error is not null)
            throw new InvalidOperationException($"Backend '{backend.Id}' returned error: {response.Error.Message}");

        if (response.Result is not JsonElement resultElement)
            return [];

        if (resultElement.TryGetProperty("tools", out var toolsElement) && toolsElement.ValueKind == JsonValueKind.Array)
            return [.. toolsElement.EnumerateArray()];

        return [];
    }

    private static JsonElement RewriteToolName(JsonElement? callParams, string originalToolName)
    {
        var node = callParams is { } p ? JsonNode.Parse(p.GetRawText())!.AsObject() : new JsonObject();
        node["name"] = originalToolName;
        return JsonSerializer.SerializeToElement(node);
    }
}
