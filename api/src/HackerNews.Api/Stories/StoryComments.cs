using System.ComponentModel;
using HackerNews.Api.Client;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Stories;

/// <summary>One comment and the replies shown under it.</summary>
/// <param name="By">Who wrote it, or <c>null</c> when it was deleted and is only kept for its replies.</param>
/// <param name="Text">Its paragraphs, as plain text.</param>
/// <param name="Truncated">The text was cut short.</param>
/// <param name="MoreReplies">Direct replies that exist on Hacker News and are not in <paramref name="Replies"/>.</param>
[ImmutableObject(true)]
public sealed record Comment(
    int Id,
    string? By,
    DateTimeOffset Time,
    IReadOnlyList<string> Text,
    bool Truncated,
    IReadOnlyList<Comment> Replies,
    int MoreReplies);

/// <summary>The first comment threads of a story, in Hacker News' ranking.</summary>
/// <param name="Total">Every comment on the story, at any depth.</param>
/// <param name="Threads">How many comments reply to the story itself.</param>
[ImmutableObject(true)]
public sealed record CommentPage(int StoryId, int Total, int Threads, IReadOnlyList<Comment> Items);

/// <summary>
/// Reads the top of a story's discussion. A discussion can hold thousands of comments and
/// each one is a request to Hacker News, so only the first threads are read, and only a few
/// replies under each. The rest are counted, not fetched, and the page links to them.
/// </summary>
public sealed class StoryComments(
    INewestStoriesProvider stories,
    IHackerNewsClient client,
    HybridCache cache,
    IOptions<HackerNewsOptions> options)
{
    public const int DefaultThreads = 5;
    public const int MaxThreads = 30;

    /// <summary>A thread, a reply to it and a reply to that.</summary>
    public const int Depth = 3;
    public const int RepliesShown = 2;
    public const int MaxTextLength = 1200;

    private readonly HackerNewsOptions _options = options.Value;

    /// <summary>
    /// The first <paramref name="threads"/> comment threads of a story, or <c>null</c> for a
    /// story on neither list. Only listed stories are read, so the endpoint cannot be used
    /// to walk the whole of Hacker News through this API.
    /// </summary>
    public async Task<CommentPage?> GetAsync(int storyId, int threads, CancellationToken cancellationToken)
    {
        if (!await IsListedAsync(storyId, cancellationToken))
        {
            return null;
        }

        // Kept as briefly as the lists, and forgotten with the story when Hacker News says it changed.
        return await cache.GetOrCreateAsync(
            $"comments:story:{storyId}:{threads}",
            token => LoadAsync(storyId, threads, token),
            new HybridCacheEntryOptions
            {
                Expiration = _options.NewestStoriesCacheDuration,
                LocalCacheExpiration = _options.NewestStoriesCacheDuration,
            },
            tags: [CachedNewestStoriesProvider.StoryTag(storyId)],
            cancellationToken: cancellationToken);
    }

    private async Task<bool> IsListedAsync(int storyId, CancellationToken cancellationToken) =>
        (await stories.GetNewestStoriesAsync(cancellationToken)).Any(story => story.Id == storyId) ||
        (await stories.GetTopStoriesAsync(cancellationToken)).Any(story => story.Id == storyId);

    private async ValueTask<CommentPage> LoadAsync(int storyId, int threads, CancellationToken cancellationToken)
    {
        // The cached story has no list of replies, so the item is read again here.
        var story = await client.GetItemAsync(storyId, cancellationToken);
        var kids = story?.Kids ?? [];

        using var slots = new SemaphoreSlim(_options.MaxConcurrentRequests);
        var items = await ReadAsync(kids.Take(threads), level: 1, slots, cancellationToken);

        return new CommentPage(storyId, story?.Descendants ?? 0, kids.Count, items);
    }

    private async Task<IReadOnlyList<Comment>> ReadAsync(
        IEnumerable<int> ids,
        int level,
        SemaphoreSlim slots,
        CancellationToken cancellationToken)
    {
        var comments = await Task.WhenAll(ids.Select(id => ReadAsync(id, level, slots, cancellationToken)));
        return [.. comments.OfType<Comment>()];
    }

    private async Task<Comment?> ReadAsync(int id, int level, SemaphoreSlim slots, CancellationToken cancellationToken)
    {
        HackerNewsItem? item;
        await slots.WaitAsync(cancellationToken);
        try
        {
            item = await client.GetItemAsync(id, cancellationToken);
        }
        finally
        {
            slots.Release();
        }

        var kids = item?.Kids ?? [];
        var gone = item is null or { Deleted: true } or { Dead: true };
        if (item is null || (gone && kids.Count == 0))
        {
            return null;
        }

        var shown = level < Depth ? kids.Take(RepliesShown).ToArray() : [];
        var replies = await ReadAsync(shown, level + 1, slots, cancellationToken);
        var (text, truncated) = gone ? ([], false) : StoryExcerpt.Paragraphs(item.Text, MaxTextLength);

        return new Comment(
            item.Id,
            gone ? null : item.By,
            DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(item.Time, 0, 253_402_300_799)),
            text,
            truncated,
            replies,
            MoreReplies: kids.Count - shown.Length);
    }
}
