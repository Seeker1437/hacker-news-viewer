using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using HackerNews.Api.Stories;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Thumbnails;

/// <summary>
/// Finds, shrinks and caches the preview image of a story's article, and learns the article's
/// description on the way. What the article offers is cached by story, so an article is read
/// once whether it is wanted for its picture or its description. Images are cached by address,
/// so a logo that a site puts on every article is downloaded once however many stories share it.
/// </summary>
public sealed partial class StoryThumbnails(
    INewestStoriesProvider newestStories,
    ArticleImageClient articles,
    ArticleSummaries summaries,
    ThumbnailThrottle throttle,
    HybridCache cache,
    IOptions<ThumbnailOptions> options,
    ILogger<StoryThumbnails> logger)
{
    private readonly ThumbnailOptions _options = options.Value;

    /// <summary>
    /// The WebP thumbnail for a story, or <c>null</c> when it has none. Only stories in the
    /// current lists are looked up, so the endpoint cannot be pointed at an arbitrary address.
    /// Reading the article also teaches <see cref="ArticleSummaries"/> its description.
    /// </summary>
    public async Task<byte[]?> GetAsync(int storyId, CancellationToken cancellationToken)
    {
        if (await FindAsync(storyId, cancellationToken) is not { Url: { } url } story)
        {
            return null;
        }

        var thumbnail = await cache.GetOrCreateAsync(
            $"thumbnails:story:{storyId}",
            token => new ValueTask<Thumbnail>(throttle.RunAsync(slot => LoadAsync(story, new Uri(url), slot), token)),
            Expiring(),
            cancellationToken: cancellationToken);

        return thumbnail.Webp;
    }

    /// <summary>
    /// Reads the article of a story that has a link and no summary, so that
    /// <see cref="ArticleSummaries"/> learns its description. No picture is fetched.
    /// </summary>
    public async Task LearnSummaryAsync(Story story, CancellationToken cancellationToken)
    {
        if (story is { Url: { } url, Summary: null })
        {
            await throttle.RunAsync(slot => PreviewAsync(story, new Uri(url), slot).AsTask(), cancellationToken);
        }
    }

    // The front page is only read for a story the newest list does not have.
    private async Task<Story?> FindAsync(int storyId, CancellationToken cancellationToken) =>
        (await newestStories.GetNewestStoriesAsync(cancellationToken)).FirstOrDefault(story => story.Id == storyId)
        ?? (await newestStories.GetTopStoriesAsync(cancellationToken)).FirstOrDefault(story => story.Id == storyId);

    private async Task<Thumbnail> LoadAsync(Story story, Uri articleUrl, CancellationToken cancellationToken)
    {
        var preview = await PreviewAsync(story, articleUrl, cancellationToken);
        if (preview.ImageUrl is null)
        {
            return Thumbnail.None;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_options.Timeout);

        try
        {
            return await GetImageAsync(preview.ImageUrl, deadline.Token);
        }
        catch (Exception exception) when (IsFetchFailure(exception, cancellationToken))
        {
            // A site that is down, slow or unwilling just means no picture for this story.
            LogNoThumbnail(logger, exception, preview.ImageUrl.Host);
            return Thumbnail.None;
        }
    }

    /// <summary>What the article offers, read once per story. A site that fails offers nothing, and that is remembered too.</summary>
    private async ValueTask<ArticlePreview> PreviewAsync(Story story, Uri articleUrl, CancellationToken cancellationToken)
    {
        var preview = await cache.GetOrCreateAsync(
            $"thumbnails:preview:{story.Id}",
            async token =>
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(_options.Timeout);

                try
                {
                    return await articles.ReadPreviewAsync(articleUrl, deadline.Token);
                }
                catch (Exception exception) when (IsFetchFailure(exception, token))
                {
                    LogNoThumbnail(logger, exception, articleUrl.Host);
                    return ArticlePreview.None;
                }
            },
            Expiring(),
            cancellationToken: cancellationToken);

        if (story.Summary is null)
        {
            // The author's own words win. The article's description only fills a gap.
            summaries.Remember(story.Id, preview.Description);
        }

        return preview;
    }

    private ValueTask<Thumbnail> GetImageAsync(Uri imageUrl, CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            $"thumbnails:image:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(imageUrl.AbsoluteUri)))}",
            async token =>
            {
                var encoded = await articles.GetImageAsync(imageUrl, token);

                return encoded is null
                    ? Thumbnail.None
                    : new Thumbnail(ThumbnailRenderer.Render(encoded, _options.Width, _options.Height));
            },
            Expiring(),
            cancellationToken: cancellationToken);

    private static bool IsFetchFailure(Exception exception, CancellationToken cancellationToken) => exception switch
    {
        // InvalidDataException is a body that claims a compression it does not have.
        HttpRequestException or IOException or InvalidDataException => true,
        // The deadline cancels too, and that is a failure of the site, not of the caller.
        OperationCanceledException => !cancellationToken.IsCancellationRequested,
        _ => false,
    };

    private HybridCacheEntryOptions Expiring() =>
        new() { Expiration = _options.CacheDuration, LocalCacheExpiration = _options.CacheDuration };

    [LoggerMessage(Level = LogLevel.Debug, Message = "Nothing usable from {Host}")]
    private static partial void LogNoThumbnail(ILogger logger, Exception exception, string host);

    [ImmutableObject(true)]
    private sealed record Thumbnail(byte[]? Webp)
    {
        public static Thumbnail None { get; } = new((byte[]?)null);
    }
}
