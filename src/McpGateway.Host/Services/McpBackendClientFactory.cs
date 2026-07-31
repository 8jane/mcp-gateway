using McpGateway.Host.Models;

namespace McpGateway.Host.Services;

public class McpBackendClientFactory(
    StreamableHttpMcpBackendClient streamableHttp,
    SseMcpBackendClient sse)
{
    public IMcpBackendClient For(McpTransport transport) => transport switch
    {
        McpTransport.Sse => sse,
        _ => streamableHttp
    };
}
