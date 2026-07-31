using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using McpGateway.Host.Models;

namespace McpGateway.Host.Services;

public class StreamableHttpMcpBackendClient(HttpClient httpClient) : IMcpBackendClient
{
    public async Task<JsonRpcResponse> SendAsync(string backendUrl, JsonRpcRequest request, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, backendUrl)
        {
            Content = JsonContent.Create(request)
        };
        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var response = await httpClient.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream);
            var json = await SseParsing.ReadFirstDataEventAsync(reader, ct)
                ?? throw new InvalidOperationException($"No SSE data event received from {backendUrl}.");
            return JsonSerializer.Deserialize<JsonRpcResponse>(json)
                ?? throw new InvalidOperationException($"Malformed JSON-RPC response from {backendUrl}.");
        }

        return await response.Content.ReadFromJsonAsync<JsonRpcResponse>(cancellationToken: ct)
            ?? throw new InvalidOperationException($"Empty JSON-RPC response from {backendUrl}.");
    }
}

internal static class SseParsing
{
    public static async Task<string?> ReadFirstDataEventAsync(StreamReader reader, CancellationToken ct)
    {
        var evt = await ReadNextEventAsync(reader, ct);
        return evt?.Data;
    }

    /// <summary>
    /// Reads one SSE event (a run of "event:"/"data:" lines terminated by a blank
    /// line). Multiple "data:" lines within one event are joined with '\n', per
    /// the SSE spec. Returns null at end of stream.
    /// </summary>
    public static async Task<(string EventType, string Data)?> ReadNextEventAsync(StreamReader reader, CancellationToken ct)
    {
        string? eventType = null;
        var dataLines = new List<string>();
        string? line;
        while ((line = await reader.ReadLineAsync(ct)) != null)
        {
            if (line.StartsWith("event:", StringComparison.Ordinal))
            {
                eventType = line["event:".Length..].Trim();
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                dataLines.Add(line["data:".Length..].TrimStart());
            }
            else if (line.Length == 0 && dataLines.Count > 0)
            {
                return (eventType ?? "message", string.Join('\n', dataLines));
            }
        }

        return dataLines.Count > 0 ? (eventType ?? "message", string.Join('\n', dataLines)) : null;
    }
}
