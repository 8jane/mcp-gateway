using System.Net.Http.Json;
using McpGateway.Host.Models;
using McpGateway.Host.Services;
using McpGateway.Host.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace McpGateway.Host.Tests;

public class VersionRoutingTests : IAsyncDisposable
{
    private readonly WebApplicationFactory<Program> _factory = new();

    [Fact]
    public async Task RequestWithVersionHeader_RoutesToMatchingVersionBackend()
    {
        await using var v1 = await VersionTestBackend.StartAsync("v1");
        await using var v2 = await VersionTestBackend.StartAsync("v2");

        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig
        {
            Id = "svc",
            Url = v1.Url,
            Version = "v1",
            AlternateVersions = new Dictionary<string, string> { ["v2"] = v2.Url }
        });

        client.DefaultRequestHeaders.Add(VersionAffinityLoadBalancingPolicy.VersionHeaderName, "v2");
        var body = await GetBodyWhenRoutedAsync(client, "/proxy/svc/which");

        Assert.Equal("v2", body);
    }

    [Fact]
    public async Task RequestWithoutVersionHeader_RoutesToDefaultVersion()
    {
        await using var v1 = await VersionTestBackend.StartAsync("v1");
        await using var v2 = await VersionTestBackend.StartAsync("v2");

        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig
        {
            Id = "svc",
            Url = v1.Url,
            Version = "v1",
            AlternateVersions = new Dictionary<string, string> { ["v2"] = v2.Url }
        });

        var body = await GetBodyWhenRoutedAsync(client, "/proxy/svc/which");

        Assert.Equal("v1", body);
    }

    [Fact]
    public async Task RequestWithLatestHeader_RoutesToDefaultVersion()
    {
        await using var v1 = await VersionTestBackend.StartAsync("v1");
        await using var v2 = await VersionTestBackend.StartAsync("v2");

        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig
        {
            Id = "svc",
            Url = v1.Url,
            Version = "v1",
            AlternateVersions = new Dictionary<string, string> { ["v2"] = v2.Url }
        });

        client.DefaultRequestHeaders.Add(VersionAffinityLoadBalancingPolicy.VersionHeaderName, "latest");
        var body = await GetBodyWhenRoutedAsync(client, "/proxy/svc/which");

        Assert.Equal("v1", body);
    }

    [Fact]
    public async Task RequestWithUnknownVersionHeader_FallsBackToDefaultVersion()
    {
        await using var v1 = await VersionTestBackend.StartAsync("v1");
        await using var v2 = await VersionTestBackend.StartAsync("v2");

        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig
        {
            Id = "svc",
            Url = v1.Url,
            Version = "v1",
            AlternateVersions = new Dictionary<string, string> { ["v2"] = v2.Url }
        });

        client.DefaultRequestHeaders.Add(VersionAffinityLoadBalancingPolicy.VersionHeaderName, "v99");
        var body = await GetBodyWhenRoutedAsync(client, "/proxy/svc/which");

        Assert.Equal("v1", body);
    }

    private static async Task<string> GetBodyWhenRoutedAsync(HttpClient client, string path, int maxAttempts = 20)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var response = await client.GetAsync(path);
            if (response.StatusCode != System.Net.HttpStatusCode.NotFound || attempt == maxAttempts)
                return await response.Content.ReadAsStringAsync();
            await Task.Delay(25);
        }

        throw new InvalidOperationException("unreachable");
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();
}
