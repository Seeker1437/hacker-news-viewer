using System.ComponentModel;
using HackerNews.Api.Client;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Stories;

/// <summary>
/// Caches at two levels. The assembled list is cached briefly so new stories show up quickly.
/// Each story is cached for longer, so refreshing the list only fetches stories not seen before.
/// </summary>
public sealed class CachedNewestStoriesProvider(
    IHackerNewsClient client,
    HybridCache cache,
    IOptions<HackerNewsOptions> options) : INewestStoriesProvider
{
    public const string NewestStoriesKey = "stories:newest";
    public const string TopStoriesKey = "stories:top";

    private readonly HackerNewsOptions _options = options.Value;

    public Task<IReadOnlyList<Story>> GetNewestStoriesAsync(CancellationToken cancellationToken) =>
        GetListAsync(NewestStoriesKey, client.GetNewestStoryIdsAsync, cancellationToken);

    // The two lists share the per-story cache, so a story on both is fetched once.
    public Task<IReadOnlyList<Story>> GetTopStoriesAsync(CancellationToken cancellationToken) =>
        GetListAsync(TopStoriesKey, client.GetTopStoryIdsAsync, cancellationToken);

    private async Task<IReadOnlyList<Story>> GetListAsync(
        string key,
        Func<CancellationToken, Task<IReadOnlyList<int>>> getIds,
        CancellationToken cancellationToken)
    {
        var snapshot = await cache.GetOrCreateAsync(
            key,
            token => LoadAsync(getIds, token),
            ExpiringAfter(_options.NewestStoriesCacheDuration),
            cancellationToken: cancellationToken);

        if (!snapshot.Complete)
        {
            // A listed story could not be read yet. Keeping this list for its full time would
            // hide that story from everyone until then, so the next read builds it again.
            // Only the missing stories are fetched: the rest are cached one by one.
            await cache.RemoveAsync(key, cancellationToken);
        }

        return snapshot.Stories;
    }

    public async Task InvalidateAsync(IReadOnlyCollection<int> storyIds, CancellationToken cancellationToken)
    {
        await cache.RemoveAsync(storyIds.Select(StoryKey), cancellationToken);
        // Whatever else was cached about those stories, such as their comments.
        await cache.RemoveByTagAsync(storyIds.Select(StoryTag), cancellationToken);
        await cache.RemoveAsync([NewestStoriesKey, TopStoriesKey], cancellationToken);
    }

    private static string StoryKey(int id) => $"stories:item:{id}";

    /// <summary>The tag for anything cached about one story, so it is forgotten together with the story.</summary>
    public static string StoryTag(int id) => $"story:{id}";

    private async ValueTask<Snapshot> LoadAsync(
        Func<CancellationToken, Task<IReadOnlyList<int>>> getIds,
        CancellationToken cancellationToken)
    {
        var ids = await getIds(cancellationToken);
        var entries = new StoryEntry[ids.Count];

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = _options.MaxConcurrentRequests,
            CancellationToken = cancellationToken,
        };

        await Parallel.ForEachAsync(
            Enumerable.Range(0, ids.Count),
            parallelOptions,
            async (index, token) => entries[index] = await GetStoryAsync(ids[index], token));

        return new Snapshot(
            [.. entries.Select(entry => entry.Story).OfType<Story>()],
            Complete: entries.All(entry => entry.Exists));
    }

    private async ValueTask<StoryEntry> GetStoryAsync(int id, CancellationToken cancellationToken)
    {
        var key = StoryKey(id);
        var entry = await cache.GetOrCreateAsync(
            key,
            (client, id),
            static async (state, token) =>
            {
                var item = await state.client.GetItemAsync(state.id, token);
                return new StoryEntry(item is not null, Story.FromItem(item));
            },
            ExpiringAfter(_options.StoryCacheDuration),
            cancellationToken: cancellationToken);

        if (!entry.Exists)
        {
            // Hacker News lists a new id a moment before the item can be read. Remembering
            // that gap would hide the story for as long as a story is cached, so it is
            // forgotten at once and the next read of the list asks again.
            await cache.RemoveAsync(key, cancellationToken);
        }

        return entry;
    }

    private static HybridCacheEntryOptions ExpiringAfter(TimeSpan duration) =>
        new() { Expiration = duration, LocalCacheExpiration = duration };

    /// <summary>A deleted or dead item exists and has no story. An item not written yet does not exist.</summary>
    [ImmutableObject(true)]
    private sealed record StoryEntry(bool Exists, Story? Story);

    [ImmutableObject(true)]
    private sealed record Snapshot(IReadOnlyList<Story> Stories, bool Complete);
}
