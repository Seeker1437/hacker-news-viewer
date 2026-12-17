using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HackerNews.Api.Client;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Live;

/// <summary>
/// Follows a Hacker News path as a stream of changes. Firebase answers a request that accepts
/// <c>text/event-stream</c> with one event now and another each time the data changes.
/// </summary>
public sealed class HackerNewsStream(HttpClient httpClient, IOptions<HackerNewsOptions> options)
{
    private readonly TimeSpan _idleTimeout = options.Value.StreamIdleTimeout;

    /// <summary>
    /// Yields once per change, with the item ids the change names (none when it names no items).
    /// Ends when Hacker News closes the stream, and is cancelled when the stream falls silent.
    /// </summary>
    public async IAsyncEnumerable<IReadOnlyList<int>> ReadChangesAsync(
        string path,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Firebase sends a keep-alive every half minute. Silence for longer means the
        // connection has died without saying so.
        using var alive = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        alive.CancelAfter(_idleTimeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.ParseAdd("text/event-stream");
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, alive.Token);
        response.EnsureSuccessStatusCode();

        await using var body = await response.Content.ReadAsStreamAsync(alive.Token);
        await foreach (var message in SseParser.Create(body).EnumerateAsync(alive.Token))
        {
            alive.CancelAfter(_idleTimeout);
            if (message.EventType is "put" or "patch")
            {
                yield return ItemIds(message.Data);
            }
        }
    }

    // The payload is {"path": ..., "data": ...}, where data is a list of ids or an object
    // holding one under "items". Anything else is a change that names no items.
    private static IReadOnlyList<int> ItemIds(string data)
    {
        try
        {
            using var document = JsonDocument.Parse(data);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("data", out var payload))
            {
                return [];
            }

            if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("items", out var items))
            {
                payload = items;
            }

            if (payload.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            List<int> ids = [];
            foreach (var element in payload.EnumerateArray())
            {
                if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var id))
                {
                    ids.Add(id);
                }
            }

            return ids;
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
