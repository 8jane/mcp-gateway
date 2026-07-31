using McpGateway.Host.Models;
using McpGateway.Host.Services;
using Yarp.ReverseProxy;
using Yarp.ReverseProxy.Configuration;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddSingleton<McpServerStore>();
builder.Services.AddSingleton<IProxyConfigProvider>(sp => sp.GetRequiredService<McpServerStore>());
builder.Services.AddSingleton<Yarp.ReverseProxy.LoadBalancing.ILoadBalancingPolicy, VersionAffinityLoadBalancingPolicy>();
builder.Services.AddReverseProxy();

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<VirtualServerStore>();
builder.Services.AddHttpClient<StreamableHttpMcpBackendClient>();
builder.Services.AddHttpClient<SseMcpBackendClient>();
builder.Services.AddSingleton<McpBackendClientFactory>();
builder.Services.AddSingleton<ToolAggregationService>();

builder.Services.AddSingleton<ApiKeyStore>();
builder.Services.AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
    .AddScheme<ApiKeyAuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
        ApiKeyAuthenticationHandler.SchemeName, _ => { });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("admin", p => p.RequireClaim("scope", "admin"))
    .AddPolicy("proxy", p => p.RequireAssertion(ctx =>
        ctx.User.HasClaim(c => c.Type == "scope" && (c.Value == "proxy" || c.Value == "admin"))));

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseAuthentication();
app.UseAuthorization();

var apiKeyStore = app.Services.GetRequiredService<ApiKeyStore>();
if (!apiKeyStore.AuthenticationEnabled)
    app.Logger.LogWarning("No API keys configured — the gateway is running with authentication disabled.");

var reverseProxy = app.MapReverseProxy();
if (apiKeyStore.AuthenticationEnabled)
    reverseProxy.RequireAuthorization("proxy");

var api = app.MapGroup("/api/servers");
if (apiKeyStore.AuthenticationEnabled)
    api.RequireAuthorization("admin");

api.MapGet("/", (McpServerStore store) => store.GetServers());

api.MapPost("/", (McpServerConfig server, McpServerStore store) =>
{
    if (string.IsNullOrWhiteSpace(server.Id) || string.IsNullOrWhiteSpace(server.Url))
        return Results.BadRequest("Id and Url are required.");
    store.AddServer(server);
    return Results.Created($"/api/servers/{server.Id}", server);
});

api.MapDelete("/{id}", (string id, McpServerStore store) =>
    store.RemoveServer(id) ? Results.NoContent() : Results.NotFound());

api.MapPatch("/{id}/toggle", (string id, McpServerStore store) =>
    store.ToggleServer(id) ? Results.Ok() : Results.NotFound());

api.MapGet("/{id}/health", (string id, IProxyStateLookup lookup) =>
    lookup.TryGetCluster($"cluster-{id}", out var cluster)
        ? Results.Ok(new { id, health = cluster.Destinations.Values.Select(d => d.Health.Active.ToString()).FirstOrDefault() ?? "Unknown" })
        : Results.NotFound());

var virtualApi = app.MapGroup("/api/virtual-servers");
if (apiKeyStore.AuthenticationEnabled)
    virtualApi.RequireAuthorization("admin");

virtualApi.MapGet("/", (VirtualServerStore store) => store.GetServers());

virtualApi.MapPost("/", (VirtualServerConfig server, VirtualServerStore store) =>
{
    if (string.IsNullOrWhiteSpace(server.Id))
        return Results.BadRequest("Id is required.");

    var (success, error) = store.AddServer(server);
    return success ? Results.Created($"/api/virtual-servers/{server.Id}", server) : Results.BadRequest(error);
});

virtualApi.MapDelete("/{id}", (string id, VirtualServerStore store) =>
    store.RemoveServer(id) ? Results.NoContent() : Results.NotFound());

var virtualMcp = app.MapGroup("/virtual");
if (apiKeyStore.AuthenticationEnabled)
    virtualMcp.RequireAuthorization("proxy");

virtualMcp.MapPost("/{id}/mcp", async (
    string id, JsonRpcRequest request, VirtualServerStore vsStore, ToolAggregationService aggregation, CancellationToken ct) =>
{
    var virtualServer = vsStore.Find(id);
    if (virtualServer is null)
        return Results.NotFound();

    switch (request.Method)
    {
        case "initialize":
            return Results.Ok(new JsonRpcResponse
            {
                Id = request.Id,
                Result = new
                {
                    protocolVersion = "2024-11-05",
                    capabilities = new { tools = new { } },
                    serverInfo = new { name = virtualServer.Name, version = "1.0.0" }
                }
            });

        case "tools/list":
            var tools = await aggregation.ListToolsAsync(virtualServer, ct);
            return Results.Ok(new JsonRpcResponse { Id = request.Id, Result = new { tools } });

        case "tools/call":
            var toolName = request.Params is { } p && p.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
            if (string.IsNullOrEmpty(toolName))
            {
                return Results.Ok(new JsonRpcResponse
                {
                    Id = request.Id,
                    Error = new JsonRpcError { Code = JsonRpcErrorCodes.InvalidParams, Message = "Missing tool name." }
                });
            }

            var callResult = await aggregation.CallToolAsync(virtualServer, toolName, request.Params, request.Id, ct);
            return Results.Ok(callResult);

        default:
            return Results.Ok(new JsonRpcResponse
            {
                Id = request.Id,
                Error = new JsonRpcError { Code = JsonRpcErrorCodes.MethodNotFound, Message = $"Method '{request.Method}' is not supported." }
            });
    }
});

app.Run();

public partial class Program;
