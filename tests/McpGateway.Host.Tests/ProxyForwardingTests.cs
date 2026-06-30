using System.Net;
using System.Net.Http.Json;
using McpGateway.Host.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace McpGateway.Host.Tests;

public class ProxyForwardingTests : IAsyncDisposable
{
    private readonly WireMockServer _backend = WireMockServer.Start();
    private readonly WebApplicationFactory<Program> _factory = new();

    [Fact]
    public async Task ProxyRequest_StripsServerPrefix_AndForwardsRemainingPath()
    {
        _backend
            .Given(Request.Create().WithPath("/tools/list").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("""{"tools":[]}"""));

        var client = await RegisterBackendAsync("github");

        var response = await GetUntilAsync(client, "/proxy/github/tools/list", code => code != HttpStatusCode.NotFound);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"tools":[]}""", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ProxyRequest_UnregisteredServerId_ReturnsNotFound()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/proxy/does-not-exist/tools/list");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ProxyRequest_AfterTogglingServerOff_ReturnsNotFound()
    {
        _backend
            .Given(Request.Create().WithPath("/tools/list").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200));

        var client = await RegisterBackendAsync("github");
        await GetUntilAsync(client, "/proxy/github/tools/list", code => code != HttpStatusCode.NotFound);

        await client.PatchAsync("/api/servers/github/toggle", content: null);

        var response = await GetUntilAsync(client, "/proxy/github/tools/list", code => code == HttpStatusCode.NotFound);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<HttpClient> RegisterBackendAsync(string id)
    {
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = id, Url = _backend.Url! });
        return client;
    }

    /// <summary>
    /// YARP swaps its route table asynchronously after the config change token
    /// fires, so the very next request after a mutation can briefly race the
    /// reload. Poll instead of asserting on the first response.
    /// </summary>
    private static async Task<HttpResponseMessage> GetUntilAsync(
        HttpClient client, string path, Func<HttpStatusCode, bool> isDone, int maxAttempts = 20)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var response = await client.GetAsync(path);
            if (isDone(response.StatusCode) || attempt == maxAttempts)
                return response;
            response.Dispose();
            await Task.Delay(25);
        }

        throw new InvalidOperationException("unreachable");
    }

    public async ValueTask DisposeAsync()
    {
        _backend.Stop();
        await _factory.DisposeAsync();
    }
}
