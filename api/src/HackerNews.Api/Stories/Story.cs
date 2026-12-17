using System.ComponentModel;
using HackerNews.Api.Client;

namespace HackerNews.Api.Stories;

// Sealed and marked immutable so HybridCache hands out the cached instance
// instead of serializing a defensive copy on every read.
[ImmutableObject(true)]
public sealed record Story(
    int Id,
    string Title,
    string? Url,
    string? By,
    DateTimeOffset Time,
    int Score = 0,
    int Comments = 0,
    string? Summary = null)
{
    private static readonly long EarliestUnixSeconds = DateTimeOffset.MinValue.ToUnixTimeSeconds();
    private static readonly long LatestUnixSeconds = DateTimeOffset.MaxValue.ToUnixTimeSeconds();

    /// <summary>Maps a Hacker News item to a story, or <c>null</c> when it is not a readable story.</summary>
    public static Story? FromItem(HackerNewsItem? item)
    {
        if (item is not { Type: "story", Deleted: false, Dead: false } || string.IsNullOrWhiteSpace(item.Title))
        {
            return null;
        }

        // One story with a timestamp no date can hold must not fail the whole feed.
        if (item.Time < EarliestUnixSeconds || item.Time > LatestUnixSeconds)
        {
            return null;
        }

        return new Story(
            item.Id,
            item.Title.Trim(),
            HttpUrlOrNull(item.Url),
            item.By,
            DateTimeOffset.FromUnixTimeSeconds(item.Time),
            // A count is never negative, whatever arrives.
            Math.Max(0, item.Score),
            Math.Max(0, item.Descendants),
            StoryExcerpt.From(item.Text));
    }

    private static string? HttpUrlOrNull(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? url
            : null;
}
