using HackerNews.Api.Live;
using HackerNews.Api.Stories;
using HackerNews.Api.Thumbnails;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace HackerNews.Api.Tests.Thumbnails;

public sealed class StoryThumbnailsTests : IDisposable
{
    private const string Image = "https://cdn.example.com/cover.png";

    private readonly ServiceProvider _services = new ServiceCollection().AddHybridCache().Services.BuildServiceProvider();
    private readonly StubWebHandler _web = new();
    private readonly Feed _feed = new();
    private readonly ThumbnailOptions _options = new();
    private readonly FeedBroadcaster _broadcaster = new();
    private readonly ArticleSummaries _summaries;
    private ThumbnailThrottle? _throttle;

    public StoryThumbnailsTests() =>
        _summaries = new ArticleSummaries(_services.GetRequiredService<IMemoryCache>(), _broadcaster, Options.Create(_options));

    public void Dispose()
    {
        _throttle?.Dispose();
        _services.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Article(int id) => $"https://news.example.com/{id}";

    private StoryThumbnails Create()
    {
        var options = Options.Create(_options);
        _throttle ??= new ThumbnailThrottle(options);

        return new StoryThumbnails(
            _feed,
            new ArticleImageClient(new HttpClient(_web), options),
            _summaries,
            _throttle,
            _services.GetRequiredService<HybridCache>(),
            options,
            NullLogger<StoryThumbnails>.Instance);
    }

    private void AddStoryWithImage(int id, string image = Image, SKColor? colour = null)
    {
        _feed.Add(id, Article(id));
        _web.AddArticle(Article(id), image);
        _web.AddImage(image, TestImages.Png(600, 400, colour));
    }

    private string? SummaryOf(int id) =>
        _summaries.Fill([new Story(id, "Story", Article(id), "author", DateTimeOffset.UnixEpoch)])[0].Summary;

    [Fact]
    public async Task Learns_the_articles_description_while_reading_it_for_its_picture()
    {
        _feed.Add(1, Article(1));
        _web.AddPage(Article(1), $"""<meta property="og:image" content="{Image}"><meta property="og:description" content="About it.">""");
        _web.AddImage(Image, TestImages.Png(600, 400));

        Assert.NotNull(await Create().GetAsync(1, Token));

        Assert.Equal("About it.", SummaryOf(1));
        Assert.Equal(1, _web.RequestCount(Article(1)));
    }

    [Fact]
    public async Task Learns_the_description_of_an_article_that_has_no_picture()
    {
        _feed.Add(1, Article(1));
        _web.AddPage(Article(1), """<meta name="description" content="Words only.">""");

        Assert.Null(await Create().GetAsync(1, Token));

        Assert.Equal("Words only.", SummaryOf(1));
    }

    [Fact]
    public async Task Does_not_replace_what_the_author_wrote()
    {
        _feed.Add(1, Article(1), summary: "From the author.");
        _web.AddPage(Article(1), """<meta property="og:description" content="From the article.">""");

        await Create().GetAsync(1, Token);

        Assert.Null(SummaryOf(1));
    }

    [Fact]
    public async Task Serves_a_front_page_story_that_is_not_among_the_newest()
    {
        _feed.AddTop(9, Article(9));
        _web.AddArticle(Article(9), Image);
        _web.AddImage(Image, TestImages.Png(600, 400));

        Assert.NotNull(await Create().GetAsync(9, Token));
    }

    [Fact]
    public async Task Returns_a_webp_of_the_configured_size()
    {
        _options.Width = 120;
        _options.Height = 80;
        AddStoryWithImage(1);

        var webp = await Create().GetAsync(1, Token);

        Assert.NotNull(webp);
        Assert.True(TestImages.IsWebp(webp));
        using var thumbnail = TestImages.Decode(webp);
        Assert.Equal((120, 80), (thumbnail.Width, thumbnail.Height));
    }

    [Fact]
    public async Task Has_nothing_for_a_story_that_is_not_in_the_feed()
    {
        AddStoryWithImage(1);

        Assert.Null(await Create().GetAsync(2, Token));
        Assert.Empty(_web.Requests);
    }

    [Fact]
    public async Task Has_nothing_for_a_story_without_a_link()
    {
        _feed.Add(1, url: null);

        Assert.Null(await Create().GetAsync(1, Token));
        Assert.Empty(_web.Requests);
    }

    [Fact]
    public async Task Reads_an_article_and_its_image_once()
    {
        AddStoryWithImage(1);

        var first = await Create().GetAsync(1, Token);
        var second = await Create().GetAsync(1, Token);

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.Equal(1, _web.RequestCount(Article(1)));
        Assert.Equal(1, _web.RequestCount(Image));
    }

    [Fact]
    public async Task Remembers_that_an_article_has_no_image()
    {
        _feed.Add(1, Article(1));
        _web.AddPage(Article(1), "<html><head><title>Plain</title></head></html>");

        Assert.Null(await Create().GetAsync(1, Token));
        Assert.Null(await Create().GetAsync(1, Token));
        Assert.Single(_web.Requests);
    }

    [Fact]
    public async Task Downloads_an_image_once_when_many_stories_share_it()
    {
        foreach (var id in Enumerable.Range(1, 5))
        {
            AddStoryWithImage(id);
        }

        var thumbnails = await Task.WhenAll(Enumerable.Range(1, 5).Select(id => Create().GetAsync(id, Token)));

        Assert.All(thumbnails, Assert.NotNull);
        Assert.Equal(1, _web.RequestCount(Image));
        Assert.Equal(6, _web.Requests.Count);
    }

    [Fact]
    public async Task Keeps_different_images_apart()
    {
        AddStoryWithImage(1, "https://cdn.example.com/red.png", SKColors.Red);
        AddStoryWithImage(2, "https://cdn.example.com/blue.png", SKColors.Blue);

        using var red = TestImages.Decode((await Create().GetAsync(1, Token))!);
        using var blue = TestImages.Decode((await Create().GetAsync(2, Token))!);

        Assert.True(red.GetPixel(10, 10).Red > 200);
        Assert.True(blue.GetPixel(10, 10).Blue > 200);
    }

    [Fact]
    public async Task Has_nothing_when_the_image_cannot_be_decoded()
    {
        _feed.Add(1, Article(1));
        _web.AddArticle(Article(1), Image);
        _web.AddImage(Image, "not an image"u8.ToArray());

        Assert.Null(await Create().GetAsync(1, Token));
    }

    [Fact]
    public async Task Has_nothing_when_the_image_is_missing()
    {
        _feed.Add(1, Article(1));
        _web.AddArticle(Article(1), Image);

        Assert.Null(await Create().GetAsync(1, Token));
    }

    public static TheoryData<Exception> SiteFailures =>
    [
        new HttpRequestException("refused"),
        new IOException("reset"),
        new InvalidDataException("the body is not the gzip it claims to be"),
        new TaskCanceledException("the site timed out"),
    ];

    [Theory]
    [MemberData(nameof(SiteFailures))]
    public async Task Has_nothing_when_the_site_fails(Exception failure)
    {
        AddStoryWithImage(1);
        _web.Failure = failure;

        Assert.Null(await Create().GetAsync(1, Token));
    }

    [Fact]
    public async Task Does_not_hide_a_failure_that_is_not_the_sites()
    {
        AddStoryWithImage(1);
        _web.Failure = new InvalidOperationException("a bug");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Create().GetAsync(1, Token));
    }

    [Fact]
    public async Task Gives_up_on_a_site_that_is_too_slow()
    {
        AddStoryWithImage(1);
        _options.Timeout = TimeSpan.FromMilliseconds(50);
        _web.Delay = TimeSpan.FromSeconds(30);

        Assert.Null(await Create().GetAsync(1, Token));
    }

    [Fact]
    public async Task Stops_when_the_caller_cancels()
    {
        AddStoryWithImage(1);
        _web.Delay = TimeSpan.FromSeconds(30);
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var pending = Create().GetAsync(1, caller.Token);
        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task Never_loads_more_articles_at_once_than_the_configured_limit()
    {
        _options.MaxConcurrentLoads = 3;
        _web.Delay = TimeSpan.FromMilliseconds(30);
        foreach (var id in Enumerable.Range(1, 12))
        {
            AddStoryWithImage(id, $"https://cdn.example.com/{id}.png");
        }

        await Task.WhenAll(Enumerable.Range(1, 12).Select(id => Create().GetAsync(id, Token)));

        Assert.Equal(3, _web.MostInFlight);
    }

    private sealed class Feed : INewestStoriesProvider
    {
        private readonly List<Story> _stories = [];
        private readonly List<Story> _top = [];

        public void Add(int id, string? url, string? summary = null) =>
            _stories.Add(new Story(id, $"Story {id}", url, "author", DateTimeOffset.UnixEpoch, Summary: summary));

        public void AddTop(int id, string? url) =>
            _top.Add(new Story(id, $"Story {id}", url, "author", DateTimeOffset.UnixEpoch));

        public Task<IReadOnlyList<Story>> GetTopStoriesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Story>>(_top);

        public Task<IReadOnlyList<Story>> GetNewestStoriesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Story>>(_stories);

        public Task InvalidateAsync(IReadOnlyCollection<int> storyIds, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
