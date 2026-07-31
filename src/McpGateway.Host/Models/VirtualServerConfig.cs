namespace McpGateway.Host.Models;

public class ToolMapping
{
    public string BackendServerId { get; set; } = "";
    public string ToolName { get; set; } = "";
    public string? Alias { get; set; }

    public string EffectiveName => Alias ?? ToolName;
}

public class VirtualServerConfig
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<ToolMapping> ToolMappings { get; set; } = [];
}
