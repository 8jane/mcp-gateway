using System.Net.Http.Json;
using McpGateway.Host.Models;
using McpGateway.Host.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace McpGateway.Host.Tests;

public class StreamingProxyTests : IAsyncDisposable
{
    private readonly WebApplicationFactory<Program> _factory = new();

    [Fact]
    public async Task ProxiedSseResponse_DeliversEventsProgressively_NotBufferedUntilComplete()
    {
        await using var backend = await SseTestBackend.StartAsync(
            events: ["first", "second", "third"],
            delayBetweenEvents: TimeSpan.FromMilliseconds(200));

        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "stream", Url = backend.Url });

        using var response = await GetWhenRoutedAsync(client, "/proxy/stream/stream");
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream);

        var arrivalTimes = new List<DateTime>();
        string? line;
        while ((line = await reader.ReadLineAsync()) != null)
        {
            if (line.StartsWith("data:"))
                arrivalTimes.Add(DateTime.UtcNow);
        }

        Assert.Equal(3, arrivalTimes.Count);

        // If the gateway buffered the whole response before forwarding it,
        // all three events would arrive back-to-back instead of tracking
        // the backend's per-event delay.
        var firstGap = arrivalTimes[1] - arrivalTimes[0];
        var secondGap = arrivalTimes[2] - arrivalTimes[1];
        Assert.True(firstGap > TimeSpan.FromMilliseconds(100), $"Expected a streamed gap, got {firstGap}");
        Assert.True(secondGap > TimeSpan.FromMilliseconds(100), $"Expected a streamed gap, got {secondGap}");
    }

    /// <summary>
    /// Same async route-table-swap race as in ProxyForwardingTests — wait for
    /// the route to become live before starting the timed read.
    /// </summary>
    private static async Task<HttpResponseMessage> GetWhenRoutedAsync(HttpClient client, string path, int maxAttempts = 20)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var response = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead);
            if (response.StatusCode != System.Net.HttpStatusCode.NotFound || attempt == maxAttempts)
                return response;
            response.Dispose();
            await Task.Delay(25);
        }

        throw new InvalidOperationException("unreachable");
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();
}
