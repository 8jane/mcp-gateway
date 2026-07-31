using System.Net;
using System.Net.Http.Json;
using McpGateway.Host.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace McpGateway.Host.Tests;

public class AuthenticationTests
{
    private static WebApplicationFactory<Program> CreateFactoryWithApiKeys() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ApiKeys:0:Name"] = "admin-user",
                    ["ApiKeys:0:Key"] = "admin-secret",
                    ["ApiKeys:0:Scopes:0"] = "admin",
                    ["ApiKeys:1:Name"] = "proxy-user",
                    ["ApiKeys:1:Key"] = "proxy-secret",
                    ["ApiKeys:1:Scopes:0"] = "proxy",
                });
            }));

    [Fact]
    public async Task GetServers_NoApiKey_ReturnsUnauthorizedWithChallenge()
    {
        await using var factory = CreateFactoryWithApiKeys();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/servers");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task GetServers_WrongApiKey_ReturnsUnauthorized()
    {
        await using var factory = CreateFactoryWithApiKeys();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "not-a-real-key");

        var response = await client.GetAsync("/api/servers");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetServers_AdminKey_ReturnsOk()
    {
        await using var factory = CreateFactoryWithApiKeys();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "admin-secret");

        var response = await client.GetAsync("/api/servers");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetServers_ProxyScopeKey_ReturnsForbidden()
    {
        await using var factory = CreateFactoryWithApiKeys();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "proxy-secret");

        var response = await client.GetAsync("/api/servers");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PostServers_AdminKey_BearerScheme_ReturnsCreated()
    {
        await using var factory = CreateFactoryWithApiKeys();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "admin-secret");

        var response = await client.PostAsJsonAsync(
            "/api/servers",
            new McpServerConfig { Id = "github", Url = "http://localhost:3000" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task GetServers_NoApiKeysConfigured_AllowsAnonymousAccess()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/servers");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
