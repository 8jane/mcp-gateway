using System.Net;
using System.Net.Http.Json;
using McpGateway.Host.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace McpGateway.Host.Tests;

public class ManagementApiTests
{
    [Fact]
    public async Task PostServers_MissingId_ReturnsBadRequest()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Url = "http://localhost:3000" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostServers_MissingUrl_ReturnsBadRequest()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "github" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostServers_Valid_ReturnsCreatedWithLocation()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/servers",
            new McpServerConfig { Id = "github", Url = "http://localhost:3000" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/api/servers/github", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task GetServers_AfterPost_ListsTheRegisteredServer()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "github", Url = "http://localhost:3000" });

        var servers = await client.GetFromJsonAsync<List<McpServerConfig>>("/api/servers");

        var server = Assert.Single(servers!);
        Assert.Equal("github", server.Id);
    }

    [Fact]
    public async Task PatchToggle_FlipsEnabledState()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();
        await client.PostAsJsonAsync(
            "/api/servers",
            new McpServerConfig { Id = "github", Url = "http://localhost:3000", Enabled = true });

        var response = await client.PatchAsync("/api/servers/github/toggle", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var servers = await client.GetFromJsonAsync<List<McpServerConfig>>("/api/servers");
        Assert.False(servers!.Single().Enabled);
    }

    [Fact]
    public async Task PatchToggle_UnknownId_ReturnsNotFound()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();

        var response = await client.PatchAsync("/api/servers/does-not-exist/toggle", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteServers_RemovesRegisteredServer()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "github", Url = "http://localhost:3000" });

        var response = await client.DeleteAsync("/api/servers/github");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var servers = await client.GetFromJsonAsync<List<McpServerConfig>>("/api/servers");
        Assert.Empty(servers!);
    }

    [Fact]
    public async Task DeleteServers_UnknownId_ReturnsNotFound()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();

        var response = await client.DeleteAsync("/api/servers/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetHealth_RegisteredServer_ReturnsUnknownBeforeFirstProbe()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/servers", new McpServerConfig { Id = "github", Url = "http://localhost:3000" });

        var response = await client.GetAsync("/api/servers/github/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();
        Assert.Equal("Unknown", body!.Health);
    }

    [Fact]
    public async Task GetHealth_UnknownId_ReturnsNotFound()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/servers/does-not-exist/health");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private record HealthResponse(string Id, string Health);
}
