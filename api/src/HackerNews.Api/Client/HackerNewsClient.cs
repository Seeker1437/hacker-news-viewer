using System.Text.Json;
using Polly;

namespace HackerNews.Api.Client;

public sealed class HackerNewsClient(HttpClient httpClient) : IHackerNewsClient
{
    public async Task<IReadOnlyList<int>> GetNewestStoryIdsAsync(CancellationToken cancellationToken) =>
        await GetAsync<int[]>("newstories.json", cancellationToken) ?? [];

    public async Task<IReadOnlyList<int>> GetTopStoryIdsAsync(CancellationToken cancellationToken) =>
        await GetAsync<int[]>("topstories.json", cancellationToken) ?? [];

    public Task<HackerNewsItem?> GetItemAsync(int id, CancellationToken cancellationToken) =>
        GetAsync<HackerNewsItem>($"item/{id}.json", cancellationToken);

    private async Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken) where T : class
    {
        try
        {
            return await httpClient.GetFromJsonAsync<T>(path, cancellationToken);
        }
        catch (Exception exception) when (IsUpstreamFailure(exception, cancellationToken))
        {
            throw new HackerNewsUnavailableException($"Hacker News request '{path}' failed.", exception);
        }
    }

    private static bool IsUpstreamFailure(Exception exception, CancellationToken cancellationToken) => exception switch
    {
        HttpRequestException or JsonException or ExecutionRejectedException => true,
        // HttpClient reports its own timeout as a cancellation the caller never asked for.
        OperationCanceledException => !cancellationToken.IsCancellationRequested,
        _ => false,
    };
}
