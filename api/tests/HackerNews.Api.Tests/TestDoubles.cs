using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using HackerNews.Api.Client;

namespace HackerNews.Api.Tests;

/// <summary>Stands in for the Hacker News HTTP API and records what was requested.</summary>
internal sealed class StubHackerNewsHandler : HttpMessageHandler
{
    private const string ItemPrefix = "/v0/item/";
    private const string JsonSuffix = ".json";

    private readonly ConcurrentQueue<string> _requestedPaths = new();

    public static Uri BaseAddress { get; } = new("https://hacker-news.test/v0/");

    public int[] NewestIds { get; set; } = [];

    public int[] TopIds { get; set; } = [];

    /// <summary>Raw item bodies by id, so tests exercise the real JSON parsing. Unknown ids answer <c>null</c>, as Hacker News does.</summary>
    public Dictionary<int, string> ItemJson { get; } = [];

    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;

    public string? BodyOverride { get; set; }

    /// <summary>When set, every request throws this instead of answering.</summary>
    public Exception? Failure { get; set; }

    public IReadOnlyCollection<string> RequestedPaths => _requestedPaths;

    public int RequestCount(string path) => _requestedPaths.Count(requested => requested == path);

    public HttpClient CreateClient() => new(this) { BaseAddress = BaseAddress };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var path = request.RequestUri!.AbsolutePath;
        _requestedPaths.Enqueue(path);

        if (Failure is not null)
        {
            throw Failure;
        }

        var response = new HttpResponseMessage(StatusCode)
        {
            Content = new StringContent(BodyOverride ?? BodyFor(path), Encoding.UTF8, "application/json"),
        };

        return Task.FromResult(response);
    }

    private string BodyFor(string path)
    {
        if (path == "/v0/newstories.json")
        {
            return JsonSerializer.Serialize(NewestIds);
        }

        if (path == "/v0/topstories.json")
        {
            return JsonSerializer.Serialize(TopIds);
        }

        if (path.StartsWith(ItemPrefix, StringComparison.Ordinal) &&
            int.TryParse(path[ItemPrefix.Length..^JsonSuffix.Length], out var id) &&
            ItemJson.TryGetValue(id, out var json))
        {
            return json;
        }

        return "null";
    }
}

internal sealed class FakeHackerNewsClient : IHackerNewsClient
{
    private int _idRequests;
    private int _itemsInFlight;
    private readonly ConcurrentQueue<int> _itemRequests = new();

    public List<int> NewestIds { get; } = [];

    public List<int> TopIds { get; } = [];

    public int TopIdRequests { get; private set; }

    public Dictionary<int, HackerNewsItem> Items { get; } = [];

    public Exception? Failure { get; set; }

    /// <summary>Item requests for these ids throw, so a load can fail part-way through.</summary>
    public Dictionary<int, Exception> ItemFailures { get; } = [];

    /// <summary>When set, the id request waits for this to complete, holding a load open.</summary>
    public TaskCompletionSource? Gate { get; set; }

    /// <summary>How long each item request stays open, so overlapping requests can be counted.</summary>
    public TimeSpan ItemDelay { get; set; }

    public int MostItemsInFlight { get; private set; }

    public int IdRequests => _idRequests;

    public IReadOnlyCollection<int> ItemRequests => _itemRequests;

    public void AddStory(int id, string title, string? url = "https://example.com/")
    {
        NewestIds.Add(id);
        Items[id] = new HackerNewsItem(id, "story", title, url, "author", 1_700_000_000 + id);
    }

    public async Task<IReadOnlyList<int>> GetNewestStoryIdsAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _idRequests);

        if (Gate is not null)
        {
            await Gate.Task.WaitAsync(cancellationToken);
        }

        return Failure is null ? [.. NewestIds] : throw Failure;
    }

    public Task<IReadOnlyList<int>> GetTopStoryIdsAsync(CancellationToken cancellationToken)
    {
        TopIdRequests++;
        return Failure is null ? Task.FromResult<IReadOnlyList<int>>([.. TopIds]) : throw Failure;
    }

    public async Task<HackerNewsItem?> GetItemAsync(int id, CancellationToken cancellationToken)
    {
        _itemRequests.Enqueue(id);

        lock (_itemRequests)
        {
            _itemsInFlight++;
            MostItemsInFlight = Math.Max(MostItemsInFlight, _itemsInFlight);
        }

        try
        {
            await Task.Delay(ItemDelay, cancellationToken);

            return ItemFailures.TryGetValue(id, out var failure) ? throw failure : Items.GetValueOrDefault(id);
        }
        finally
        {
            lock (_itemRequests)
            {
                _itemsInFlight--;
            }
        }
    }
}
