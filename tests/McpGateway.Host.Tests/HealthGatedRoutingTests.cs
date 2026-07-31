using System.Net;
using System.Net.Http.Json;
using McpGateway.Host.Models;
using McpGateway.Host.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace McpGateway.Host.Tests;

public class HealthGatedRoutingTests : IAsyncDisposable
{
    private readonly WebApplicationFactory<Program> _factory = new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["HealthCheck:IntervalSeconds"] = "0.1",
                    ["HealthCheck:TimeoutSeconds"] = "0.5"
                })));

    [Fact]
    public async Task ProxyRequest_BackendMarkedUnhealthy_DoesNotReachTheBackend()
    {
        await using var backend = await FailingHealthCheckBackend.StartAsync();
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "flaky", Url = backend.Url });

        await WaitForHealthStatusAsync(client, "flaky", "Unhealthy");

        var response = await client.GetAsync("/proxy/flaky/anything");

        // A request that reached the backend would come back 200 (backend's / and
        // everything else succeeds except its own health-check root path logic
        // below); YARP itself should refuse to forward once the destination is
        // marked unhealthy.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(0, backend.ForwardedRequestCount);
    }

    private static async Task WaitForHealthStatusAsync(HttpClient client, string id, string expected, int maxAttempts = 100)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var response = await client.GetFromJsonAsync<HealthResponse>($"/api/servers/{id}/health");
            if (response!.Health == expected)
                return;
            await Task.Delay(50);
        }

        throw new InvalidOperationException($"Backend '{id}' never reached health status '{expected}'.");
    }

    private record HealthResponse(string Id, string Health);

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();
}
