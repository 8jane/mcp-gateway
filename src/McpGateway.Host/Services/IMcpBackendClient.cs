using McpGateway.Host.Models;

namespace McpGateway.Host.Services;

public interface IMcpBackendClient
{
    Task<JsonRpcResponse> SendAsync(string backendUrl, JsonRpcRequest request, CancellationToken ct);
}
