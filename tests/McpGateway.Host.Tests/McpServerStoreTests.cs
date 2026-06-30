using McpGateway.Host.Models;
using McpGateway.Host.Services;
using Microsoft.Extensions.Configuration;

namespace McpGateway.Host.Tests;

public class McpServerStoreTests
{
    private static McpServerStore CreateStore() =>
        new(new ConfigurationBuilder().Build());

    [Fact]
    public void Constructor_NoInitialServers_ProducesEmptyConfig()
    {
        var store = CreateStore();

        var config = store.GetConfig();

        Assert.Empty(config.Routes);
        Assert.Empty(config.Clusters);
    }

    [Fact]
    public void AddServer_CreatesMatchingRouteAndCluster()
    {
        var store = CreateStore();

        store.AddServer(new McpServerConfig { Id = "github", Url = "http://localhost:3000" });

        var config = store.GetConfig();
        var route = Assert.Single(config.Routes);
        var cluster = Assert.Single(config.Clusters);

        Assert.Equal("route-github", route.RouteId);
        Assert.Equal("cluster-github", route.ClusterId);
        Assert.Equal("/proxy/github/{**rest}", route.Match.Path);
        Assert.Equal("http://localhost:3000", cluster.Destinations!["default"].Address);
    }

    [Fact]
    public void AddServer_DuplicateId_ReplacesRatherThanDuplicates()
    {
        var store = CreateStore();

        store.AddServer(new McpServerConfig { Id = "github", Url = "http://localhost:3000" });
        store.AddServer(new McpServerConfig { Id = "github", Url = "http://localhost:4000" });

        var config = store.GetConfig();
        var cluster = Assert.Single(config.Clusters);
        Assert.Equal("http://localhost:4000", cluster.Destinations!["default"].Address);
        Assert.Single(store.GetServers());
    }

    [Fact]
    public void AddServer_Disabled_IsExcludedFromConfig()
    {
        var store = CreateStore();

        store.AddServer(new McpServerConfig { Id = "github", Url = "http://localhost:3000", Enabled = false });

        var config = store.GetConfig();
        Assert.Empty(config.Routes);
        Assert.Empty(config.Clusters);
    }

    [Fact]
    public void RemoveServer_UnknownId_ReturnsFalseAndLeavesConfigUnchanged()
    {
        var store = CreateStore();
        store.AddServer(new McpServerConfig { Id = "github", Url = "http://localhost:3000" });

        var removed = store.RemoveServer("does-not-exist");

        Assert.False(removed);
        Assert.Single(store.GetConfig().Routes);
    }

    [Fact]
    public void RemoveServer_KnownId_RemovesRouteAndCluster()
    {
        var store = CreateStore();
        store.AddServer(new McpServerConfig { Id = "github", Url = "http://localhost:3000" });

        var removed = store.RemoveServer("github");

        Assert.True(removed);
        Assert.Empty(store.GetConfig().Routes);
        Assert.Empty(store.GetConfig().Clusters);
    }

    [Fact]
    public void ToggleServer_UnknownId_ReturnsFalse()
    {
        var store = CreateStore();

        Assert.False(store.ToggleServer("does-not-exist"));
    }

    [Fact]
    public void ToggleServer_DisablesEnabledServer_RemovesItFromConfig()
    {
        var store = CreateStore();
        store.AddServer(new McpServerConfig { Id = "github", Url = "http://localhost:3000", Enabled = true });

        var toggled = store.ToggleServer("github");

        Assert.True(toggled);
        Assert.Empty(store.GetConfig().Routes);
        Assert.False(store.GetServers().Single().Enabled);
    }

    [Fact]
    public void ToggleServer_EnablesDisabledServer_AddsItBackToConfig()
    {
        var store = CreateStore();
        store.AddServer(new McpServerConfig { Id = "github", Url = "http://localhost:3000", Enabled = false });

        store.ToggleServer("github");

        Assert.Single(store.GetConfig().Routes);
        Assert.True(store.GetServers().Single().Enabled);
    }

    [Fact]
    public void Mutation_SignalsPreviousConfigChangeToken_SoYarpReloads()
    {
        var store = CreateStore();
        var originalConfig = store.GetConfig();

        store.AddServer(new McpServerConfig { Id = "github", Url = "http://localhost:3000" });

        Assert.True(originalConfig.ChangeToken.HasChanged);
        Assert.False(store.GetConfig().ChangeToken.HasChanged);
        Assert.NotSame(originalConfig, store.GetConfig());
    }

    [Fact]
    public void GetServers_ReturnsSnapshot_NotLiveReferenceToInternalState()
    {
        var store = CreateStore();
        store.AddServer(new McpServerConfig { Id = "github", Url = "http://localhost:3000" });

        var snapshot = store.GetServers();
        store.AddServer(new McpServerConfig { Id = "gitlab", Url = "http://localhost:3001" });

        Assert.Single(snapshot);
    }
}
