using McpGateway.Host.Models;

namespace McpGateway.Host.Services;

public class VirtualServerStore
{
    private readonly object _lock = new();
    private readonly List<VirtualServerConfig> _servers = [];

    public IReadOnlyList<VirtualServerConfig> GetServers()
    {
        lock (_lock) return [.. _servers];
    }

    public VirtualServerConfig? Find(string id)
    {
        lock (_lock) return _servers.FirstOrDefault(s => s.Id == id);
    }

    public (bool Success, string? Error) AddServer(VirtualServerConfig server)
    {
        var duplicateNames = server.ToolMappings
            .GroupBy(m => m.EffectiveName)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        if (duplicateNames.Count > 0)
        {
            return (false,
                $"Duplicate tool name(s): {string.Join(", ", duplicateNames)}. Use an alias to disambiguate.");
        }

        lock (_lock)
        {
            _servers.RemoveAll(s => s.Id == server.Id);
            _servers.Add(server);
        }

        return (true, null);
    }

    public bool RemoveServer(string id)
    {
        lock (_lock) return _servers.RemoveAll(s => s.Id == id) > 0;
    }
}
