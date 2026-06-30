using McpGateway.Host.Models;
using McpGateway.Host.Services;
using Yarp.ReverseProxy;
using Yarp.ReverseProxy.Configuration;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddSingleton<McpServerStore>();
builder.Services.AddSingleton<IProxyConfigProvider>(sp => sp.GetRequiredService<McpServerStore>());
builder.Services.AddReverseProxy();

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapReverseProxy();

var api = app.MapGroup("/api/servers");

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

app.Run();

public partial class Program;
