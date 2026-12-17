using System.Collections.Concurrent;
using HackerNews.Api.Stories;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Thumbnails;

/// <summary>
/// Reads, in the background, the articles of stories that are being shown without a summary.
/// A summary must not depend on a browser asking for a picture: one that has the picture
/// cached, or shows none, would otherwise never cause the article to be read.
/// </summary>
public sealed partial class SummaryReader(
    IServiceScopeFactory scopes,
    IHostApplicationLifetime lifetime,
    IOptions<ThumbnailOptions> options,
    ILogger<SummaryReader> logger)
{
    private readonly bool _enabled = options.Value.ReadSummariesAhead;

    // A story on a page that several readers open at once is read once.
    private readonly ConcurrentDictionary<int, byte> _reading = new();

    /// <summary>Starts reading the article of each story that has a link and no summary. Never waits for them.</summary>
    public void ReadAhead(IEnumerable<Story> stories)
    {
        if (!_enabled)
        {
            return;
        }

        foreach (var story in stories)
        {
            if (story is { Url: not null, Summary: null } && _reading.TryAdd(story.Id, 0))
            {
                _ = ReadAsync(story);
            }
        }
    }

    private async Task ReadAsync(Story story)
    {
        try
        {
            // The request that asked goes on without this, and may end before it does.
            await Task.Yield();
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider
                .GetRequiredService<StoryThumbnails>()
                .LearnSummaryAsync(story, lifetime.ApplicationStopping);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            // Nothing awaits this task, so a failure would otherwise vanish.
            LogReadFailed(exception, story.Id);
        }
        finally
        {
            _reading.TryRemove(story.Id, out _);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read the article of story {StoryId} for its summary")]
    private partial void LogReadFailed(Exception exception, int storyId);
}
