using Microsoft.AspNetCore.Http;
using Yarp.ReverseProxy.LoadBalancing;
using Yarp.ReverseProxy.Model;

namespace McpGateway.Host.Services;

/// <summary>
/// Picks a destination by the X-MCP-Server-Version request header, matching a
/// destination whose Metadata["version"] equals the header value. Falls back
/// to the destination tagged Metadata["isDefault"] = "true" when the header is
/// absent, "latest", or names a version that isn't registered.
/// </summary>
public class VersionAffinityLoadBalancingPolicy : ILoadBalancingPolicy
{
    public const string PolicyName = "VersionAffinity";
    public const string VersionMetadataKey = "version";
    public const string IsDefaultMetadataKey = "isDefault";
    public const string VersionHeaderName = "X-MCP-Server-Version";

    public string Name => PolicyName;

    public DestinationState? PickDestination(
        HttpContext context, ClusterState cluster, IReadOnlyList<DestinationState> availableDestinations)
    {
        if (availableDestinations.Count == 0)
            return null;

        var requestedVersion = context.Request.Headers[VersionHeaderName].ToString();
        if (!string.IsNullOrEmpty(requestedVersion) && !string.Equals(requestedVersion, "latest", StringComparison.OrdinalIgnoreCase))
        {
            var match = availableDestinations.FirstOrDefault(d => HasMetadataValue(d, VersionMetadataKey, requestedVersion));
            if (match is not null)
                return match;
        }

        return availableDestinations.FirstOrDefault(d => HasMetadataValue(d, IsDefaultMetadataKey, "true"))
            ?? availableDestinations[0];
    }

    private static bool HasMetadataValue(DestinationState destination, string key, string expectedValue) =>
        destination.Model.Config.Metadata is { } metadata
        && metadata.TryGetValue(key, out var value)
        && string.Equals(value, expectedValue, StringComparison.OrdinalIgnoreCase);
}
