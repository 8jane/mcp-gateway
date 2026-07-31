using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using McpGateway.Host.Models;

namespace McpGateway.Host.Services;

/// <summary>
/// Speaks the legacy MCP SSE transport: GET opens an event stream whose first
/// event ("endpoint") gives the URL to POST JSON-RPC requests to; responses
/// arrive asynchronously as "message" events on that same stream.
/// </summary>
public class SseMcpBackendClient(HttpClient httpClient) : IMcpBackendClient
{
    public async Task<JsonRpcResponse> SendAsync(string backendUrl, JsonRpcRequest request, CancellationToken ct)
    {
        using var sseRequest = new HttpRequestMessage(HttpMethod.Get, backendUrl);
        sseRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var sseResponse = await httpClient.SendAsync(sseRequest, HttpCompletionOption.ResponseHeadersRead, ct);
        sseResponse.EnsureSuccessStatusCode();

        await using var stream = await sseResponse.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        var endpointEvent = await SseParsing.ReadNextEventAsync(reader, ct);
        if (endpointEvent is not { EventType: "endpoint" })
            throw new InvalidOperationException($"Expected an 'endpoint' SSE event from {backendUrl}.");

        var postUrl = ResolveEndpointUrl(backendUrl, endpointEvent.Value.Data);

        using var postResponse = await httpClient.PostAsJsonAsync(postUrl, request, ct);
        postResponse.EnsureSuccessStatusCode();

        while (true)
        {
            var evt = await SseParsing.ReadNextEventAsync(reader, ct);
            if (evt is null)
                throw new InvalidOperationException($"SSE stream from {backendUrl} closed before a response arrived.");
            if (evt.Value.EventType != "message")
                continue;

            var response = JsonSerializer.Deserialize<JsonRpcResponse>(evt.Value.Data)
                ?? throw new InvalidOperationException($"Malformed JSON-RPC message from {backendUrl}.");

            if (JsonRpcIdsMatch(request.Id, response.Id))
                return response;
        }
    }

    private static string ResolveEndpointUrl(string backendUrl, string endpointData)
    {
        if (Uri.TryCreate(endpointData, UriKind.Absolute, out var absolute))
            return absolute.ToString();

        var baseUri = new Uri(backendUrl);
        return new Uri(new Uri(baseUri.GetLeftPart(UriPartial.Authority)), endpointData).ToString();
    }

    private static bool JsonRpcIdsMatch(JsonElement? requestId, JsonElement? responseId)
    {
        if (requestId is null || responseId is null)
            return true;

        return JsonElement.DeepEquals(requestId.Value, responseId.Value);
    }
}
