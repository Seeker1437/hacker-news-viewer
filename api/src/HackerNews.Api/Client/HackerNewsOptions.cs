using System.ComponentModel.DataAnnotations;

namespace HackerNews.Api.Client;

public sealed class HackerNewsOptions
{
    public const string SectionName = "HackerNews";

    [Required]
    public Uri BaseAddress { get; set; } = new("https://hacker-news.firebaseio.com/v0/");

    [Range(1, 64)]
    public int MaxConcurrentRequests { get; set; } = 20;

    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan NewestStoriesCacheDuration { get; set; } = TimeSpan.FromSeconds(30);

    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan StoryCacheDuration { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Follow Hacker News' change streams, so the cache and open pages learn of changes as they happen.</summary>
    public bool LiveUpdates { get; set; } = true;

    /// <summary>How many pages may hold a live-update stream open at once. Each one costs a connection and a small queue.</summary>
    [Range(1, 100_000)]
    public int MaxLiveConnections { get; set; } = 1000;

    /// <summary>How long a change stream may stay silent before it is taken for dead and reopened.</summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:10:00")]
    public TimeSpan StreamIdleTimeout { get; set; } = TimeSpan.FromSeconds(90);
}
