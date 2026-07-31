using McpGateway.Host.Models;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Health;

namespace McpGateway.Host.Services;

public class McpServerStore : IProxyConfigProvider
{
    private readonly object _lock = new();
    private readonly List<McpServerConfig> _servers = [];
    private readonly TimeSpan _healthCheckInterval;
    private readonly TimeSpan _healthCheckTimeout;
    private McpProxyConfig _config;

    public McpServerStore(IConfiguration configuration)
    {
        _healthCheckInterval = TimeSpan.FromSeconds(configuration.GetValue("HealthCheck:IntervalSeconds", 30.0));
        _healthCheckTimeout = TimeSpan.FromSeconds(configuration.GetValue("HealthCheck:TimeoutSeconds", 10.0));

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

    private McpProxyConfig BuildConfig(IEnumerable<McpServerConfig> servers)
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

            var destinations = new Dictionary<string, DestinationConfig>
            {
                ["default"] = new DestinationConfig
                {
                    Address = s.Url,
                    Metadata = new Dictionary<string, string>
                    {
                        [VersionAffinityLoadBalancingPolicy.VersionMetadataKey] = s.Version,
                        [VersionAffinityLoadBalancingPolicy.IsDefaultMetadataKey] = "true"
                    }
                }
            };

            foreach (var (version, url) in s.AlternateVersions)
            {
                destinations[$"v-{version}"] = new DestinationConfig
                {
                    Address = url,
                    Metadata = new Dictionary<string, string>
                    {
                        [VersionAffinityLoadBalancingPolicy.VersionMetadataKey] = version
                    }
                };
            }

            clusters.Add(new ClusterConfig
            {
                ClusterId = $"cluster-{s.Id}",
                LoadBalancingPolicy = s.AlternateVersions.Count > 0 ? VersionAffinityLoadBalancingPolicy.PolicyName : null,
                HealthCheck = new HealthCheckConfig
                {
                    AvailableDestinationsPolicy = HealthCheckConstants.AvailableDestinations.HealthyAndUnknown,
                    Active = new ActiveHealthCheckConfig
                    {
                        Enabled = true,
                        Interval = _healthCheckInterval,
                        Timeout = _healthCheckTimeout,
                        Policy = "ConsecutiveFailures",
                        Path = "/"
                    }
                },
                Destinations = destinations
            });
        }

        return new McpProxyConfig(routes, clusters);
    }
}
