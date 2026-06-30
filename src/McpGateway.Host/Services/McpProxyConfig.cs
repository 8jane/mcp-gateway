using Microsoft.Extensions.Primitives;
using Yarp.ReverseProxy.Configuration;

namespace McpGateway.Host.Services;

public sealed class McpProxyConfig : IProxyConfig
{
    private readonly CancellationTokenSource _cts = new();

    public McpProxyConfig(IReadOnlyList<RouteConfig> routes, IReadOnlyList<ClusterConfig> clusters)
    {
        Routes = routes;
        Clusters = clusters;
        ChangeToken = new CancellationChangeToken(_cts.Token);
    }

    public IReadOnlyList<RouteConfig> Routes { get; }
    public IReadOnlyList<ClusterConfig> Clusters { get; }
    public IChangeToken ChangeToken { get; }

    public void SignalChange() => _cts.Cancel();
}
