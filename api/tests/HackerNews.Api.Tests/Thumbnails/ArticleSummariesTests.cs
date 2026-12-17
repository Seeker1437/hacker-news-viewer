using HackerNews.Api.Live;
using HackerNews.Api.Stories;
using HackerNews.Api.Thumbnails;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Tests.Thumbnails;

public sealed class ArticleSummariesTests : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly FeedBroadcaster _broadcaster = new();
    private readonly ArticleSummaries _summaries;

    public ArticleSummariesTests() =>
        _summaries = new ArticleSummaries(_cache, _broadcaster, Options.Create(new ThumbnailOptions()));

    public void Dispose() => _cache.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Story NewStory(int id, string? summary = null) =>
        new(id, $"Story {id}", "https://example.com/", "author", DateTimeOffset.UnixEpoch, Summary: summary);

    [Fact]
    public void Fills_a_remembered_description_into_a_story_that_has_no_summary()
    {
        _summaries.Remember(2, "What the article says.");

        var stories = _summaries.Fill([NewStory(1), NewStory(2)]);

        Assert.Equal([null, "What the article says."], stories.Select(story => story.Summary));
    }

    [Fact]
    public void Leaves_the_authors_own_summary_alone()
    {
        _summaries.Remember(1, "From the article.");

        Assert.Equal("From the author.", _summaries.Fill([NewStory(1, "From the author.")])[0].Summary);
    }

    [Fact]
    public void Keeps_a_description_as_the_plain_text_it_is_cut_to_the_excerpt_length()
    {
        // A description is text, not HTML. What looks like a tag is part of what it says.
        _summaries.Remember(1, "Why  Vec<T> &amp; friends\nare fast " + new string('x', 400));

        var summary = _summaries.Fill([NewStory(1)])[0].Summary!;

        Assert.StartsWith("Why Vec<T> &amp; friends are fast xxx", summary);
        Assert.Equal(StoryExcerpt.MaxLength, summary.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task Remembers_and_announces_nothing_when_there_is_nothing_to_read(string? description)
    {
        using var listening = new CancellationTokenSource();
        var events = _broadcaster.Subscribe(listening.Token)!.GetAsyncEnumerator(Token);

        _summaries.Remember(1, description);
        _broadcaster.Publish(new Heartbeat());

        Assert.True(await events.MoveNextAsync());
        Assert.IsType<Heartbeat>(events.Current);
        Assert.Null(_summaries.Fill([NewStory(1)])[0].Summary);
        await listening.CancelAsync();
    }

    [Fact]
    public async Task Tells_open_pages_what_it_learned()
    {
        using var listening = new CancellationTokenSource();
        var events = _broadcaster.Subscribe(listening.Token)!.GetAsyncEnumerator(Token);

        _summaries.Remember(7, "It's new.");

        Assert.True(await events.MoveNextAsync());
        Assert.Equal(new SummaryFound(7, "It's new."), events.Current);
        await listening.CancelAsync();
    }
}
