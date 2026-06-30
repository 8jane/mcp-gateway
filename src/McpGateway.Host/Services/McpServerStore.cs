using McpGateway.Host.Models;
using Yarp.ReverseProxy.Configuration;

namespace McpGateway.Host.Services;

public class McpServerStore : IProxyConfigProvider
{
    private readonly object _lock = new();
    private readonly List<McpServerConfig> _servers = [];
    private McpProxyConfig _config;

    public McpServerStore(IConfiguration configuration)
    {
        var initial = configuration.GetSection("McpServers").Get<List<McpServerConfig>>() ?? [];
        _servers.AddRange(initial);
        _config = BuildConfig(_servers);
    }

    public IProxyConfig GetConfig() => _config;

    public IReadOnlyList<McpServerConfig> GetServers()
    {
        lock (_lock) return [.. _servers];
    }

    public void AddServer(McpServerConfig server)
    {
        lock (_lock)
        {
            _servers.RemoveAll(s => s.Id == server.Id);
            _servers.Add(server);
            Reload();
        }
    }

    public bool RemoveServer(string id)
    {
        lock (_lock)
        {
            var removed = _servers.RemoveAll(s => s.Id == id) > 0;
            if (removed) Reload();
            return removed;
        }
    }

    public bool ToggleServer(string id)
    {
        lock (_lock)
        {
            var server = _servers.FirstOrDefault(s => s.Id == id);
            if (server is null) return false;
            server.Enabled = !server.Enabled;
            Reload();
            return true;
        }
    }

    private void Reload()
    {
        var old = _config;
        _config = BuildConfig(_servers);
        old.SignalChange();
    }

    private static McpProxyConfig BuildConfig(IEnumerable<McpServerConfig> servers)
    {
        var routes = new List<RouteConfig>();
        var clusters = new List<ClusterConfig>();

        foreach (var s in servers.Where(s => s.Enabled))
        {
            routes.Add(new RouteConfig
            {
                RouteId = $"route-{s.Id}",
                ClusterId = $"cluster-{s.Id}",
                Match = new RouteMatch { Path = $"/proxy/{s.Id}/{{**rest}}" },
                Transforms =
                [
                    new Dictionary<string, string> { ["PathPattern"] = "/{**rest}" }
                ]
            });

            clusters.Add(new ClusterConfig
            {
                ClusterId = $"cluster-{s.Id}",
                HealthCheck = new HealthCheckConfig
                {
                    Active = new ActiveHealthCheckConfig
                    {
                        Enabled = true,
                        Interval = TimeSpan.FromSeconds(30),
                        Timeout = TimeSpan.FromSeconds(10),
                        Policy = "ConsecutiveFailures",
                        Path = "/"
                    }
                },
                Destinations = new Dictionary<string, DestinationConfig>
                {
                    ["default"] = new DestinationConfig { Address = s.Url }
                }
            });
        }

        return new McpProxyConfig(routes, clusters);
    }
}
