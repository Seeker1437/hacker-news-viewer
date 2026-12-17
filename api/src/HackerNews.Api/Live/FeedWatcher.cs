using System.Collections.Frozen;
using System.Threading.Channels;
using HackerNews.Api.Client;
using HackerNews.Api.Stories;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Live;

/// <summary>
/// Keeps the cache current without waiting for it to expire. It follows two Hacker News
/// streams, forgets what they say has changed, reads the feed again and tells open pages
/// what is different. A timer does the same reading, so a broken stream only makes news slower.
/// </summary>
public sealed partial class FeedWatcher(
    IServiceScopeFactory scopes,
    FeedBroadcaster broadcaster,
    IOptions<HackerNewsOptions> options,
    TimeProvider time,
    ILogger<FeedWatcher> logger) : BackgroundService
{
    private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestRetryDelay = TimeSpan.FromMinutes(1);

    // Hacker News lists a new story a moment before the story itself can be read.
    private static readonly TimeSpan SecondLook = TimeSpan.FromSeconds(2);

    private readonly HackerNewsOptions _options = options.Value;

    // One pending "read the feed again" is enough however many notices arrive at once.
    private readonly Channel<bool> _readAgain = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    private volatile FrozenSet<int> _feedIds = [];

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.LiveUpdates)
        {
            return Task.CompletedTask;
        }

        _readAgain.Writer.TryWrite(true);
        return Task.WhenAll(
            // This stream sends the whole list each time. That says the list changed, not that
            // every story on it did, so only the lists are forgotten and the stories stay cached.
            FollowAsync("newstories.json", _ => [], lookTwice: true, stoppingToken),
            // Most changes on Hacker News are comments and old stories. Only stories on the two lists matter here.
            FollowAsync(
                "updates.json",
                ids => ids.Where(_feedIds.Contains).ToArray() is { Length: > 0 } ours ? ours : null,
                lookTwice: false,
                stoppingToken),
            TickAsync(stoppingToken),
            PublishChangesAsync(stoppingToken));
    }

    /// <param name="staleStories">The stories a notice makes stale, or <c>null</c> when it does not concern the feed.</param>
    /// <param name="lookTwice">Read the feed a second time shortly after each notice.</param>
    private async Task FollowAsync(
        string path,
        Func<IReadOnlyList<int>, IReadOnlyCollection<int>?> staleStories,
        bool lookTwice,
        CancellationToken stoppingToken)
    {
        var retryDelay = FirstRetryDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // A new client for each connection, so a long-lived watcher never pins one
                // handler and its DNS answer for the life of the process.
                await using var scope = scopes.CreateAsyncScope();
                var stream = scope.ServiceProvider.GetRequiredService<HackerNewsStream>();

                await foreach (var ids in stream.ReadChangesAsync(path, stoppingToken))
                {
                    retryDelay = FirstRetryDelay;
                    if (staleStories(ids) is { } stale)
                    {
                        await InvalidateAsync(stale, stoppingToken);
                        _readAgain.Writer.TryWrite(true);
                        if (lookTwice)
                        {
                            _ = ReadAgainAfterAsync(SecondLook, stoppingToken);
                        }
                    }
                }

                LogStreamClosed(path);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogStreamFailed(exception, path, retryDelay);
            }

            try
            {
                await Task.Delay(retryDelay, time, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            retryDelay = retryDelay * 2 < LongestRetryDelay ? retryDelay * 2 : LongestRetryDelay;
        }
    }

    private async Task ReadAgainAfterAsync(TimeSpan delay, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(delay, time, stoppingToken);
            _readAgain.Writer.TryWrite(true);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task TickAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_options.NewestStoriesCacheDuration, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                broadcaster.Publish(new Heartbeat());
                _readAgain.Writer.TryWrite(true);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task PublishChangesAsync(CancellationToken stoppingToken)
    {
        IReadOnlyList<Story>? newest = null;
        IReadOnlyList<Story>? top = null;
        try
        {
            await foreach (var _ in _readAgain.Reader.ReadAllAsync(stoppingToken))
            {
                // Each list is read on its own, so one that cannot be read does not silence the other.
                var currentNewest = await ReadAsync((provider, token) => provider.GetNewestStoriesAsync(token), stoppingToken);
                var currentTop = await ReadAsync((provider, token) => provider.GetTopStoriesAsync(token), stoppingToken);

                try
                {
                    IEnumerable<FeedEvent> changes = newest is null || currentNewest is null
                        ? []
                        : FeedDiff.Between(newest, currentNewest);

                    // The front page only reports counts. Its order moves all the time, and a
                    // story that is on both lists has already been reported by the first.
                    if (top is not null && currentTop is not null)
                    {
                        changes = changes.Union(FeedDiff.Between(top, currentTop).OfType<StoryChanged>());
                    }

                    foreach (var feedEvent in changes)
                    {
                        broadcaster.Publish(feedEvent);
                    }
                }
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    LogReadFailed(exception);
                }

                newest = currentNewest ?? newest;
                top = currentTop ?? top;
                _feedIds = (newest ?? []).Concat(top ?? []).Select(story => story.Id).ToFrozenSet();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    // A failure here must never end the loop above: it would stop live updates for good
    // while the rest of the API carried on as if nothing were wrong.
    private async Task<IReadOnlyList<Story>?> ReadAsync(
        Func<INewestStoriesProvider, CancellationToken, Task<IReadOnlyList<Story>>> read,
        CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await read(scope.ServiceProvider.GetRequiredService<INewestStoriesProvider>(), stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            LogReadFailed(exception);
            return null;
        }
    }

    private async Task InvalidateAsync(IReadOnlyCollection<int> storyIds, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider
            .GetRequiredService<INewestStoriesProvider>()
            .InvalidateAsync(storyIds, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Hacker News closed the {Path} stream. Reconnecting.")]
    private partial void LogStreamClosed(string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Path} stream failed. Retrying in {RetryDelay}.")]
    private partial void LogStreamFailed(Exception exception, string path, TimeSpan retryDelay);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read the feed after a change. The next change or tick tries again.")]
    private partial void LogReadFailed(Exception exception);
}
