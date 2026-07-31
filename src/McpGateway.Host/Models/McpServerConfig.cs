namespace McpGateway.Host.Models;

public enum McpTransport
{
    StreamableHttp,
    Sse
}

public class McpServerConfig
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public McpTransport Transport { get; set; } = McpTransport.StreamableHttp;

    /// <summary>Active/default version served when no X-MCP-Server-Version header is sent.</summary>
    public string Version { get; set; } = "v1.0.0";

    /// <summary>Additional versions of this server, reachable via X-MCP-Server-Version. Keyed by version string.</summary>
    public Dictionary<string, string> AlternateVersions { get; set; } = [];
}
