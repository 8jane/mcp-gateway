# mcp-gateway

## What this project is

A scoped-down C# reimplementation of the MCP gateway functionality from
[mcp-gateway-registry](../mcp-gateway-registry) (Python/FastAPI), a Mark-owned
sibling project at `~/MyCode/mcp-gateway-registry`. That project is a full
control plane (gateway, asset registry, A2A hub, semantic search, 7-IdP auth,
admin UI). This project intentionally rebuilds **only the MCP gateway piece**:
a single endpoint that centralizes access to many backend MCP servers, plus a
management UI to register/control those servers. Agents, skills registry,
A2A, semantic search, and multi-IdP auth are explicitly out of scope.

Treat `mcp-gateway-registry` as the reference spec, not as code to port
mechanically — re-derive the design in idiomatic C#/ASP.NET Core rather than
transliterating Python.

Full history of the design discussion (replatform-vs-rebuild reasoning,
effort estimates, architecture decisions) is in [Conversation-WIP.md](Conversation-WIP.md)
at the repo root. Read it for the "why" behind decisions below.

## Key architectural decision

The reference project's "MCP proxy" is actually **NGINX + Python-generated
config**, not an application-layer proxy. For this project we're instead
building a real application-layer gateway in C# using **YARP**
(`Yarp.ReverseProxy`) with a dynamic, in-memory `IProxyConfigProvider` —
no NGINX dependency. Routes/clusters are rebuilt and hot-swapped whenever
a backend MCP server is registered, removed, or toggled.

Reference for protocol-level tricky parts (SSE vs streamable-HTTP transport
detection, auth header handling) is `mcp-gateway-registry/registry/core/mcp_client.py`.

## Current state

`.NET 10` / `Yarp.ReverseProxy 2.3.0`. Single project: `src/McpGateway.Host`.

- `Models/McpServerConfig.cs` — backend MCP server record (`Id`, `Name`, `Url`, `Enabled`)
- `Services/McpProxyConfig.cs` — YARP `IProxyConfig` implementation (routes/clusters + change token)
- `Services/McpServerStore.cs` — YARP `IProxyConfigProvider`; thread-safe in-memory store of registered servers; rebuilds + hot-swaps YARP config on mutation
- `Program.cs` — wires YARP and exposes a management API:
  - `GET /api/servers`
  - `POST /api/servers`
  - `DELETE /api/servers/{id}`
  - `PATCH /api/servers/{id}/toggle`
  - `GET /api/servers/{id}/health` — active health check status (`Unknown`/`Healthy`/`Unhealthy`), via YARP's built-in `ConsecutiveFailures` active health check (30s interval, probes `/` on each backend)

Routing pattern: a server registered with `Id = "github"` is reachable at
`/proxy/github/{**rest}`, which strips the prefix and forwards `/{rest}` to
that server's configured `Url`. This is per-server routing (not yet the
aggregating "all tools, one endpoint" pattern the original project uses via
its virtual MCP server) — aggregation is a planned next layer on top of this.

Build is clean (`dotnet build`, zero warnings), 23 unit tests pass
(`dotnet test`), and runtime is verified: `dotnet run`, register/toggle/delete
via `/api/servers`, and `/proxy/{id}/{**rest}` confirmed to forward correctly
to a live backend (route disappears on toggle-off/delete, reappears on
toggle-on).

## Planned phases (not yet started beyond MVP gateway core)

1. MCP proxy core (this) — session routing via YARP
2. Server registry API hardening (health checks)
3. Auth (API key or single OAuth provider) at the gateway edge
4. Management UI (React or Blazor — undecided)
5. Tool aggregation layer (single virtual endpoint exposing merged tools/list across all registered servers, routing tools/call to the right backend)
6. Docker packaging

## Working agreement

- Keep this a separate git repo from `mcp-gateway-registry` (different
  toolchains, different `.gitignore` needs — `bin/`/`obj/` vs
  `__pycache__/`/`.venv/`).
- No git repo has been initialized here yet.
