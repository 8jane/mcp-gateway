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

- `Models/McpServerConfig.cs` — backend MCP server record (`Id`, `Name`, `Url`,
  `Enabled`, `Transport` (`StreamableHttp`/`Sse`), `Version`, `AlternateVersions`)
- `Models/VirtualServerConfig.cs` — virtual server record (`Id`, `Name`,
  `ToolMappings`: `{BackendServerId, ToolName, Alias?}`)
- `Models/JsonRpc.cs` — minimal hand-rolled JSON-RPC 2.0 request/response DTOs
- `Models/ApiKeyOptions.cs` — API key config entry (`Name`, `Key`, `Scopes`)
- `Services/McpProxyConfig.cs` — YARP `IProxyConfig` implementation (routes/clusters + change token)
- `Services/McpServerStore.cs` — YARP `IProxyConfigProvider`; thread-safe in-memory store of registered servers; rebuilds + hot-swaps YARP config on mutation; tags destinations with version metadata and sets `AvailableDestinationsPolicy = HealthyAndUnknown` so unhealthy destinations are actually excluded from traffic, not just reported
- `Services/VirtualServerStore.cs` — in-memory CRUD for virtual servers; rejects registration if two tool mappings resolve to the same effective (alias-or-original) name
- `Services/ApiKeyStore.cs` / `ApiKeyAuthenticationHandler.cs` — API-key auth scheme (`Authorization: Bearer <key>` or `X-Api-Key`), constant-time comparison, scope claims (`admin`, `proxy`)
- `Services/VersionAffinityLoadBalancingPolicy.cs` — custom YARP `ILoadBalancingPolicy`; picks a destination by the `X-MCP-Server-Version` request header, falling back to the default version
- `Services/{StreamableHttp,Sse}McpBackendClient.cs` + `McpBackendClientFactory.cs` — send JSON-RPC (`tools/list`/`tools/call`) to a backend over either transport
- `Services/ToolAggregationService.cs` — merges `tools/list` across a virtual server's backends (alias-renamed, 60s cache, per-backend failures degrade gracefully rather than failing the whole call), routes `tools/call` to the right backend, rewriting the tool name back to the backend's original
- `Program.cs` — wires YARP, auth, and exposes:
  - `GET/POST/DELETE /api/servers`, `PATCH /api/servers/{id}/toggle`,
    `GET /api/servers/{id}/health` (requires `admin` scope if any API keys are configured)
  - `GET/POST/DELETE /api/virtual-servers` (requires `admin` scope)
  - `POST /proxy/{id}/{**rest}` — per-server passthrough (requires `proxy` scope)
  - `POST /virtual/{id}/mcp` — aggregated endpoint; dispatches `initialize`/`tools/list`/`tools/call` (requires `proxy` scope)
  - If no API keys are configured (`ApiKeys` config section empty), auth is skipped entirely and a startup warning is logged — keeps local dev/tests frictionless.

Routing pattern: a server registered with `Id = "github"` is reachable at
`/proxy/github/{**rest}`, which strips the prefix and forwards `/{rest}` to
that server's configured `Url`. Virtual servers add an aggregating layer on
top: `POST /virtual/{id}/mcp` exposes a merged `tools/list` across several
backend servers (with per-tool aliasing to avoid name collisions) and routes
`tools/call` to whichever backend actually owns that tool.

Build is clean (`dotnet build`, zero warnings from project code — only
pre-existing NuGet advisory warnings unrelated to this work), 42 unit/integration
tests pass (`dotnet test`), and runtime is verified via `dotnet run` end-to-end
(server/virtual-server registration, `tools/list` merge, `tools/call` routing,
auth enforcement when `ApiKeys` is configured).

Explicitly out of scope (see the effort-scoping conversation for why): multi-IdP/OAuth
(API-key only), RFC 9728 protected-resource-metadata challenge responses,
`resources/*`/`prompts/*` aggregation, gateway-managed outbound credentials to
backends, persistent storage (everything is in-memory, matching the original
`McpServerStore` design).

## Planned phases

1. ~~MCP proxy core~~ — done (YARP-based per-server routing)
2. ~~Server registry API hardening (health checks)~~ — done (active health
   checks + `AvailableDestinationsPolicy` so unhealthy destinations are excluded from traffic)
3. ~~Auth (API key) at the gateway edge~~ — done
4. Management UI (React or Blazor — undecided) — not started
5. ~~Tool aggregation layer~~ — done (`/virtual/{id}/mcp`); `resources/*`/`prompts/*`
   aggregation remains a stretch item
6. Docker packaging — not started

## Working agreement

- Keep this a separate git repo from `mcp-gateway-registry` (different
  toolchains, different `.gitignore` needs — `bin/`/`obj/` vs
  `__pycache__/`/`.venv/`).
- No git repo has been initialized here yet.
